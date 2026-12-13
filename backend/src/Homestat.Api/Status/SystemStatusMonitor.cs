using System.Reflection;
using System.Threading.Channels;
using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Status;

/// <summary>
/// Keeps the <see cref="SystemStatus"/> current and announces it each time it changes. The database and the Notification
/// queue are read again when told the queue changed, and every few seconds, which is how a lost database and a failure
/// leaving the 24-hour window are noticed.
/// </summary>
public sealed class SystemStatusMonitor : BackgroundService
{
    private static readonly TimeSpan RereadEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan FailedWindow = TimeSpan.FromHours(24);

    private readonly NpgsqlDataSource _db;
    private readonly LiveEvents _events;
    private readonly TimeProvider _clock;
    private readonly ILogger<SystemStatusMonitor> _log;
    private readonly Lock _changing = new();
    private readonly Channel<bool> _stale = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private SystemStatus _current;

    public SystemStatusMonitor(NpgsqlDataSource db, LiveEvents events, TimeProvider clock, ILogger<SystemStatusMonitor> log)
    {
        _db = db;
        _events = events;
        _clock = clock;
        _log = log;
        var startedAt = clock.GetUtcNow();
        _current = new SystemStatus(
            new BrokerConnection(false, startedAt),
            new DatabaseConnection(false),
            new NotificationQueueStatus(0, 0, 0, null),
            new BackendInfo(Version(), startedAt));
    }

    public SystemStatus Current => Volatile.Read(ref _current);

    // Read once before the backend serves anything, so its first answer is already true and the change from the
    // placeholder above isn't announced.
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        var (database, queue) = await ReadAsync(cancellationToken);
        _current = _current with { Database = database, Notifications = queue ?? _current.Notifications };
        await base.StartAsync(cancellationToken);
    }

    /// <summary>Has the Notification queue read again soon, because a Notification was queued or a try was recorded.</summary>
    public void NotificationsChanged() => _stale.Writer.TryWrite(true);

    public void BrokerChanged(bool connected)
    {
        lock (_changing)
        {
            if (_current.Broker.Connected != connected)
                Change(_current with { Broker = new BrokerConnection(connected, _clock.GetUtcNow()) });
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RereadEvery, _clock);
        var ticking = TickAsync(timer, stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _stale.Reader.ReadAsync(stoppingToken);
                // Read outside the lock: a database that takes seconds to refuse mustn't hold up news of the broker.
                var (database, queue) = await ReadAsync(stoppingToken);
                lock (_changing)
                    Change(_current with { Database = database, Notifications = queue ?? _current.Notifications });
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            await ticking.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task TickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        while (await timer.WaitForNextTickAsync(stoppingToken))
            _stale.Writer.TryWrite(true);
    }

    /// <returns>No queue figures when the database can't be read, so the last ones read stay.</returns>
    private async Task<(DatabaseConnection, NotificationQueueStatus?)> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var conn = await _db.OpenConnectionAsync(cancellationToken);
            var queue = await conn.QuerySingleAsync<QueueRow>(new CommandDefinition("""
                select
                    count(*) filter (where status = 'queued')::int as Queued,
                    count(*) filter (where status = 'retrying')::int as Retrying,
                    count(*) filter (where status = 'failed' and failed_at > @failedSince)::int as FailedLast24Hours,
                    max(sent_at) as LastDeliveredAt
                from notifications
                """, new { failedSince = _clock.GetUtcNow() - FailedWindow }, cancellationToken: cancellationToken));
            return (new DatabaseConnection(true), new NotificationQueueStatus(
                queue.Queued, queue.Retrying, queue.FailedLast24Hours,
                queue.LastDeliveredAt is { } sent ? new DateTimeOffset(DateTime.SpecifyKind(sent, DateTimeKind.Utc)) : null));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (Current.Database.Connected)
                _log.LogWarning(ex, "Lost the connection to the database");
            return (new DatabaseConnection(false), null);
        }
    }

    private void Change(SystemStatus next)
    {
        if (next == _current)
            return;
        Volatile.Write(ref _current, next);
        _events.Publish(LiveEventTypes.SystemStatusChanged, next);
    }

    private static string Version() =>
        typeof(SystemStatusMonitor).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    private sealed record QueueRow(int Queued, int Retrying, int FailedLast24Hours, DateTime? LastDeliveredAt);
}
