using Dapper;
using Homestat.Api.Contract;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Metrics;

public sealed class MetricCatalog(NpgsqlDataSource db, LiveEvents events, TimeProvider clock)
{
    private const string SelectConflicts = "select device_id as DeviceId, metric, unit, kind, raised_at as RaisedAt from metric_conflicts";

    private readonly SemaphoreSlim _changing = new(1, 1);

    /// <summary>
    /// Defines each Metric the Device announces that isn't defined yet, and raises a Metric Conflict for each one
    /// it announces with a different unit or kind. Its conflicts on Metrics it now announces the Metric's way, or
    /// no longer announces at all, are resolved.
    /// </summary>
    /// <remarks>The Device's Sensors must already be recorded.</remarks>
    public Task RecordAnnounceAsync(string deviceId, AnnounceMessage announce) => OneChangeAtATimeAsync(async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var defined = new List<string>();
        foreach (var metric in announce.Sensors.SelectMany(s => s.Metrics))
        {
            var inserted = await conn.ExecuteAsync("""
                insert into metrics (key, announced_name, unit, kind) values (@key, @name, @unit, @kind)
                on conflict (key) do nothing
                """, new { key = metric.Key, name = metric.Name, unit = metric.Unit, kind = KindToDb(metric.Kind) }, tx);
            if (inserted == 1)
                defined.Add(metric.Key);
        }
        var changes = await ReconcileConflictsAsync(conn, tx, deviceId: deviceId, metric: null);
        await tx.CommitAsync();
        foreach (var key in defined)
            await PublishMetricAsync(LiveEventTypes.MetricDefined, key);
        changes.Publish(events);
    });

    /// <param name="displayName">Null to go back to the default name.</param>
    /// <returns>False when there is no such Metric.</returns>
    public Task<bool> RenameAsync(string key, string? displayName) => OneChangeAtATimeAsync(async () =>
    {
        if ((await QueryMetricsAsync(key)).SingleOrDefault() is not { } before)
            return false;
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("update metrics set display_name = @displayName where key = @key", new { key, displayName });
        if ((displayName ?? before.DefaultName) != before.Name)
            await PublishMetricAsync(LiveEventTypes.MetricChanged, key);
        return true;
    });

    /// <summary>The Metrics whose Readings from the Device are held, because of an open Metric Conflict.</summary>
    public async Task<IReadOnlySet<string>> HeldMetricsAsync(string deviceId)
    {
        await using var conn = await db.OpenConnectionAsync();
        return (await conn.QueryAsync<string>("select metric from metric_conflicts where device_id = @deviceId", new { deviceId })).ToHashSet();
    }

    /// <summary>Settles an open Metric Conflict; the Device's Readings for the Metric are no longer held from then on.</summary>
    public Task<ResolveResult> ResolveConflictAsync(string deviceId, string metric, MetricConflictResolution resolution) => OneChangeAtATimeAsync(async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var conflict = await conn.QuerySingleOrDefaultAsync<ConflictRow>($"""
            {SelectConflicts}
            where device_id = @deviceId and metric = @metric
            """, new { deviceId, metric }, tx);
        if (conflict is null)
            return ResolveResult.NoSuchConflict;

        // A Metric never changes kind: its earlier Readings would mix numbers and yes/no values under one key. A Device
        // announcing the other kind stays held until its firmware announces this kind again or uses a new Metric key.
        if (await conn.ExecuteScalarAsync<string>("select kind from metrics where key = @metric", new { metric }, tx) != conflict.Kind)
            return ResolveResult.KindsDiffer;

        ConflictChanges changes;
        if (resolution == MetricConflictResolution.Adopt)
        {
            await conn.ExecuteAsync("update metrics set unit = @Unit where key = @Metric", conflict, tx);
            // Units accepted as meaning the old unit say nothing about the new one.
            await conn.ExecuteAsync("delete from accepted_units where metric = @metric", new { metric }, tx);
            changes = await ReconcileConflictsAsync(conn, tx, deviceId: null, metric: metric);
        }
        else
        {
            await conn.ExecuteAsync("""
                insert into accepted_units (device_id, metric, unit) values (@DeviceId, @Metric, @Unit)
                on conflict (device_id, metric) do update set unit = excluded.unit
                """, conflict, tx);
            changes = await ReconcileConflictsAsync(conn, tx, deviceId: deviceId, metric: metric);
        }
        await tx.CommitAsync();
        if (resolution == MetricConflictResolution.Adopt)
            await PublishMetricAsync(LiveEventTypes.MetricChanged, metric);
        changes.Publish(events);
        return ResolveResult.Resolved;
    });

    public enum ResolveResult
    {
        Resolved,
        NoSuchConflict,
        KindsDiffer,
    }

    /// <summary>Drops a forgotten Device's conflicts and the units the Admin accepted from it, so it comes back fresh.</summary>
    public Task ForgetDeviceAsync(string deviceId) => OneChangeAtATimeAsync(async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await conn.ExecuteAsync("delete from metric_conflicts where device_id = @deviceId", new { deviceId }, tx);
        await conn.ExecuteAsync("delete from accepted_units where device_id = @deviceId", new { deviceId }, tx);
        await tx.CommitAsync();
    });

    public Task<IReadOnlyList<Metric>> ListAsync() => QueryMetricsAsync(null);

    public async Task<IReadOnlyList<MetricConflict>> ListConflictsAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<ConflictRow>($"""
            {SelectConflicts}
            where exists (select 1 from devices d where d.id = device_id and d.discovered_at is not null)
            order by raised_at, device_id, metric
            """);
        return rows.Select(r => r.ToConflict()).ToList();
    }

    // Makes the open conflicts of one Device, or of every Device announcing one Metric, match what those
    // Devices announce, given the Metrics' definitions and the units the Admin has accepted.
    private async Task<ConflictChanges> ReconcileConflictsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string? deviceId, string? metric)
    {
        var filter = new { deviceId, metric };
        var expected = (await conn.QueryAsync<ConflictRow>("""
            select m.device_id as DeviceId, m.key as Metric, m.unit, m.kind, null::timestamptz as RaisedAt
            from sensor_metrics m
            join devices d on d.id = m.device_id and d.discovered_at is not null
            join metrics def on def.key = m.key
            left join accepted_units a on a.device_id = m.device_id and a.metric = m.key
            where (m.unit is distinct from def.unit or m.kind <> def.kind)
              and not (m.kind = def.kind and a.unit is not null and a.unit = m.unit)
              and (@deviceId::text is null or m.device_id = @deviceId) and (@metric::text is null or m.key = @metric)
            """, filter, tx)).ToDictionary(c => (c.DeviceId, c.Metric));
        var open = (await conn.QueryAsync<ConflictRow>($"""
            {SelectConflicts}
            where (@deviceId::text is null or device_id = @deviceId) and (@metric::text is null or metric = @metric)
            """, filter, tx)).ToDictionary(c => (c.DeviceId, c.Metric));

        var now = clock.GetUtcNow();
        var changes = new ConflictChanges();
        foreach (var (pair, conflict) in expected)
        {
            // Announcing the same disagreement again (as on every reconnect) is the same conflict, not a new one.
            if (open.TryGetValue(pair, out var current) && current.Unit == conflict.Unit && current.Kind == conflict.Kind)
                continue;
            await conn.ExecuteAsync("""
                insert into metric_conflicts (device_id, metric, unit, kind, raised_at) values (@DeviceId, @Metric, @Unit, @Kind, @now)
                on conflict (device_id, metric) do update set unit = excluded.unit, kind = excluded.kind, raised_at = excluded.raised_at
                """, new { conflict.DeviceId, conflict.Metric, conflict.Unit, conflict.Kind, now }, tx);
            changes.Raised.Add(conflict.ToConflict(now));
        }
        foreach (var conflict in open.Values.Where(c => !expected.ContainsKey((c.DeviceId, c.Metric))))
        {
            await conn.ExecuteAsync("delete from metric_conflicts where device_id = @DeviceId and metric = @Metric", conflict, tx);
            changes.Resolved.Add(conflict.ToConflict());
        }
        return changes;
    }

    // Catalog changes run one at a time: resolving a conflict can change what every Device's announce
    // means, so it mustn't interleave with an announce being checked against the old definition.
    private async Task<T> OneChangeAtATimeAsync<T>(Func<Task<T>> change)
    {
        await _changing.WaitAsync();
        try
        {
            return await change();
        }
        finally
        {
            _changing.Release();
        }
    }

    private Task OneChangeAtATimeAsync(Func<Task> change) =>
        OneChangeAtATimeAsync(async () =>
        {
            await change();
            return true;
        });

    private async Task PublishMetricAsync(string type, string key)
    {
        if ((await QueryMetricsAsync(key)).SingleOrDefault() is { } metric)
            events.Publish(type, metric);
    }

    /// <param name="key">Null for every Metric.</param>
    private async Task<IReadOnlyList<Metric>> QueryMetricsAsync(string? key)
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<MetricRow>("""
            select key, coalesce(display_name, announced_name) as name, announced_name as DefaultName, unit, kind
            from metrics where @key::text is null or key = @key
            order by key
            """, new { key });
        return rows.Select(r => new Metric(r.Key, r.Name, r.DefaultName, r.Unit, KindFromDb(r.Kind))).ToList();
    }

    private static string KindToDb(MetricKind kind) => kind.ToString().ToLowerInvariant();

    private static MetricKind KindFromDb(string kind) => Enum.Parse<MetricKind>(kind, ignoreCase: true);

    private sealed class ConflictChanges
    {
        public List<MetricConflict> Raised { get; } = [];
        public List<MetricConflict> Resolved { get; } = [];

        public void Publish(LiveEvents events)
        {
            foreach (var conflict in Resolved)
                events.Publish(LiveEventTypes.MetricConflictResolved, conflict);
            foreach (var conflict in Raised)
                events.Publish(LiveEventTypes.MetricConflictRaised, conflict);
        }
    }

    private sealed record MetricRow(string Key, string Name, string DefaultName, string? Unit, string Kind);

    private sealed record ConflictRow(string DeviceId, string Metric, string? Unit, string Kind, DateTime? RaisedAt)
    {
        public MetricConflict ToConflict(DateTimeOffset? raisedAt = null) =>
            new(DeviceId, Metric, Unit, KindFromDb(Kind), raisedAt ?? new DateTimeOffset(DateTime.SpecifyKind(RaisedAt!.Value, DateTimeKind.Utc)));
    }
}
