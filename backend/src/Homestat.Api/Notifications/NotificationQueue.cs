using System.Threading.Channels;
using Dapper;
using Homestat.Api.Live;
using Homestat.Api.Status;
using Npgsql;

namespace Homestat.Api.Notifications;

/// <summary>The durable queue of Notifications, which is also their log.</summary>
public sealed class NotificationQueue(NpgsqlDataSource db, LiveEvents events, SystemStatusMonitor systemStatus, TimeProvider clock)
{
    private const string SelectNotifications = $"select {Columns} from notifications";

    private readonly Channel<bool> _work = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Queues a Notification to be sent at once.</summary>
    public async Task<Notification> EnqueueAsync(Guid personId, string personName, NotificationSubject subject, string text)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var notification = await EnqueueAsync(conn, tx, personId, personName, subject, text);
        await tx.CommitAsync();
        Announce([notification]);
        return notification;
    }

    /// <summary>
    /// Queues a Notification as part of the caller's transaction. Pass it to <see cref="Announce"/> once that commits:
    /// until then nobody else can see it.
    /// </summary>
    /// <param name="alertId">The Alert it is about, if any.</param>
    /// <param name="deviceId">The Device it tells an Admin went offline or came back, if any.</param>
    public async Task<Notification> EnqueueAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid personId, string personName, NotificationSubject subject, string text,
        Guid? alertId = null, string? deviceId = null)
    {
        var now = clock.GetUtcNow();
        var row = await conn.QuerySingleAsync<NotificationRow>($"""
            insert into notifications (person_id, person_name, subject, text, status, queued_at, next_attempt_at, alert_id, device_id)
            values (@personId, @personName, @subject, @text, 'queued', @now, @now, @alertId, @deviceId)
            returning {Columns}
            """, new { personId, personName, subject = ToDb(subject), text, now, alertId, deviceId }, tx);
        return row.ToNotification();
    }

    /// <summary>
    /// Queues a system Notification to every Admin, as part of the caller's transaction, so it goes to whoever is an Admin
    /// when it is sent. Pass them to <see cref="Announce"/> once that commits.
    /// </summary>
    /// <param name="deviceId">The Device it tells an Admin went offline or came back, if any.</param>
    public async Task<IReadOnlyList<Notification>> EnqueueToAdminsAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, NotificationSubject subject, string text, string? deviceId = null)
    {
        var admins = await conn.QueryAsync<(Guid Id, string Name)>(
            "select id, name from persons where is_admin order by lower(name), id", transaction: tx);
        var queued = new List<Notification>();
        foreach (var (personId, name) in admins)
            queued.Add(await EnqueueAsync(conn, tx, personId, name, subject, text, deviceId: deviceId));
        return queued;
    }

    /// <summary>Announces Notifications queued in a transaction that has committed, and has them sent.</summary>
    public void Announce(IReadOnlyCollection<Notification> queued)
    {
        foreach (var notification in queued)
            events.Publish(LiveEventTypes.NotificationQueued, notification);
        if (queued.Count > 0)
        {
            Wake();
            systemStatus.NotificationsChanged();
        }
    }

    /// <summary>Tells the dispatcher there may be Notifications due.</summary>
    public void Wake() => _work.Writer.TryWrite(true);

    public async Task WaitForWorkAsync(CancellationToken cancellationToken) => await _work.Reader.ReadAsync(cancellationToken);

    /// <summary>The Notification that has waited longest of those due at <paramref name="now"/>, with where to send it.</summary>
    public async Task<Due?> NextDueAsync(DateTimeOffset now)
    {
        await using var conn = await db.OpenConnectionAsync();
        var due = await conn.QuerySingleOrDefaultAsync<DueRow>("""
            select n.id, n.text, n.attempts, p.phone, p.api_key as ApiKey
            from notifications n left join persons p on p.id = n.person_id
            where n.status in ('queued', 'retrying') and n.next_attempt_at <= @now
            order by n.next_attempt_at, n.queued_at, n.id
            limit 1
            """, new { now });
        return due is null ? null : new Due(due.Id, due.Text, due.Attempts, due.Phone is null ? null : new Recipient(due.Phone, due.ApiKey!));
    }

    /// <summary>Records how a try went, or that the Notification can't be tried, and announces it.</summary>
    /// <param name="nextAttemptAt">When to try again, while retrying.</param>
    public async Task RecordAsync(Guid id, NotificationStatus status, int attempts, string? lastError, DateTimeOffset? nextAttemptAt, DateTimeOffset? sentAt)
    {
        await using var conn = await db.OpenConnectionAsync();
        var row = await conn.QuerySingleAsync<NotificationRow>($"""
            update notifications
            set status = @status, attempts = @attempts, last_error = @lastError, next_attempt_at = @nextAttemptAt, sent_at = @sentAt,
                failed_at = case when @status = 'failed' then @now end
            where id = @id
            returning {Columns}
            """, new { id, status = ToDb(status), attempts, lastError, nextAttemptAt, sentAt, now = clock.GetUtcNow() });
        events.Publish(LiveEventTypes.NotificationChanged, row.ToNotification());
        systemStatus.NotificationsChanged();
    }

    /// <summary>The newest Notifications first.</summary>
    /// <param name="personId">Only this Person's, if given.</param>
    /// <param name="status">Only those with this status, if given.</param>
    /// <param name="alertId">Only those about this Alert, if given.</param>
    /// <param name="deviceId">Only those telling the Admins that this Device went offline or came back, if given.</param>
    public async Task<IReadOnlyList<Notification>> ListAsync(Guid? personId, NotificationStatus? status, Guid? alertId, string? deviceId, int limit)
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<NotificationRow>($"""
            {SelectNotifications}
            where (@personId::uuid is null or person_id = @personId) and (@status::text is null or status = @status)
                and (@alertId::uuid is null or alert_id = @alertId) and (@deviceId::text is null or device_id = @deviceId)
            order by queued_at desc, id
            limit @limit
            """, new { personId, status = status is { } s ? ToDb(s) : null, alertId, deviceId, limit });
        return rows.Select(r => r.ToNotification()).ToList();
    }

    private const string Columns = """
        id, person_id as PersonId, person_name as PersonName, subject, text, status, attempts, last_error as LastError,
        queued_at as QueuedAt, next_attempt_at as NextAttemptAt, sent_at as SentAt, alert_id as AlertId, device_id as DeviceId
        """;

    private static string ToDb(NotificationSubject subject) => subject switch
    {
        NotificationSubject.Test => "test",
        NotificationSubject.AlertFired => "alert-fired",
        NotificationSubject.AlertResolved => "alert-resolved",
        NotificationSubject.AlertReminder => "alert-reminder",
        NotificationSubject.DeviceOffline => "device-offline",
        NotificationSubject.DeviceOnline => "device-online",
        NotificationSubject.RolloutFailed => "rollout-failed",
        _ => throw new ArgumentOutOfRangeException(nameof(subject)),
    };

    private static string ToDb(NotificationStatus status) => status.ToString().ToLowerInvariant();

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <param name="Recipient">Null when the Person was deleted after it was queued.</param>
    public sealed record Due(Guid Id, string Text, int Attempts, Recipient? Recipient);

    public sealed record Recipient(string Phone, string ApiKey);

    private sealed record DueRow(Guid Id, string Text, int Attempts, string? Phone, string? ApiKey);

    private sealed record NotificationRow(
        Guid Id, Guid? PersonId, string PersonName, string Subject, string Text, string Status, int Attempts, string? LastError,
        DateTime QueuedAt, DateTime? NextAttemptAt, DateTime? SentAt, Guid? AlertId, string? DeviceId)
    {
        public Notification ToNotification() => new(
            Id, PersonId, PersonName,
            Enum.GetValues<NotificationSubject>().Single(s => ToDb(s) == Subject),
            Text,
            Enum.Parse<NotificationStatus>(Status, ignoreCase: true),
            Attempts, LastError, AsUtc(QueuedAt),
            NextAttemptAt is { } next ? AsUtc(next) : null,
            SentAt is { } sent ? AsUtc(sent) : null,
            AlertId, DeviceId);
    }
}
