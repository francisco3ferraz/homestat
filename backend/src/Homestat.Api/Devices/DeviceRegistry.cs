using System.Collections.Concurrent;
using Dapper;
using Homestat.Api.Alerts;
using Homestat.Api.Contract;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Devices;

public sealed class DeviceRegistry(NpgsqlDataSource db, LiveEvents events, AlertService alerts)
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _changing = new();

    public Task RecordAnnounceAsync(string id, AnnounceMessage announce, DateTimeOffset now, DateTimeOffset? seenAt) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var wasDiscovered = await conn.ExecuteScalarAsync<bool>(
            "select exists (select 1 from devices where id = @id and discovered_at is not null for update)", new { id }, tx);
        await conn.ExecuteAsync("""
            insert into devices (id, announced_name, discovered_at, last_seen_at) values (@id, @name, @now, @seenAt)
            on conflict (id) do update set
                announced_name = excluded.announced_name,
                discovered_at = coalesce(devices.discovered_at, excluded.discovered_at),
                last_seen_at = coalesce(excluded.last_seen_at, devices.last_seen_at)
            """, new { id, name = announce.Name, now, seenAt }, tx);
        await conn.ExecuteAsync("delete from sensors where device_id = @id", new { id }, tx);
        await conn.ExecuteAsync(
            "insert into sensors (device_id, key, position) values (@id, @key, @position)",
            announce.Sensors.Select((s, i) => new { id, key = s.Key, position = i }), tx);
        await conn.ExecuteAsync("""
            insert into sensor_metrics (device_id, sensor_key, key, position, name, unit, kind, interval_seconds)
            values (@id, @sensorKey, @key, @position, @name, @unit, @kind, @interval)
            """,
            announce.Sensors.SelectMany(s => s.Metrics.Select((m, i) => new
            {
                id,
                sensorKey = s.Key,
                key = m.Key,
                position = i,
                name = m.Name,
                unit = m.Unit,
                kind = KindToDb(m.Kind),
                interval = m.Interval,
            })), tx);
        await tx.CommitAsync();
        await PublishAsync(wasDiscovered ? LiveEventTypes.DeviceChanged : LiveEventTypes.DeviceDiscovered, id);
    });

    public Task RecordStatusAsync(string id, bool online, DateTimeOffset? seenAt) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var wasOnline = await conn.ExecuteScalarAsync<bool?>("select online from devices where id = @id for update", new { id }, tx);
        await conn.ExecuteAsync("""
            insert into devices (id, online, last_seen_at) values (@id, @online, @seenAt)
            on conflict (id) do update set
                online = excluded.online,
                last_seen_at = coalesce(excluded.last_seen_at, devices.last_seen_at)
            """, new { id, online, seenAt }, tx);
        await tx.CommitAsync();
        // The broker replays the retained status whenever the backend subscribes, and a Device may repeat it;
        // only a real switch is online or offline, and a repeat changes at most when it was last seen.
        if (wasOnline != online)
            await PublishAsync(online ? LiveEventTypes.DeviceOnline : LiveEventTypes.DeviceOffline, id);
        else if (seenAt is not null)
            await PublishAsync(LiveEventTypes.DeviceChanged, id);
    });

    public async Task RecordSeenAsync(string id, DateTimeOffset seenAt)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            insert into devices (id, last_seen_at) values (@id, @seenAt)
            on conflict (id) do update set last_seen_at = excluded.last_seen_at
            """, new { id, seenAt });
    }

    public Task<PlaceResult> PlaceAsync(string id, Guid roomId) => OneChangeAtATimeAsync(id, async () =>
    {
        try
        {
            return await MoveAsync(id, roomId) ? PlaceResult.Placed : PlaceResult.NoSuchDevice;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return PlaceResult.NoSuchRoom;
        }
    });

    /// <returns>False when there is no such Device.</returns>
    public Task<bool> UnplaceAsync(string id) => OneChangeAtATimeAsync(id, () => MoveAsync(id, null));

    /// <param name="roomId">Null to make it an Unassigned Device.</param>
    /// <returns>False when there is no such Device.</returns>
    private async Task<bool> MoveAsync(string id, Guid? roomId)
    {
        // Its Alerts were heard about in the old Room; they end rather than carry on in front of another audience.
        var moved = false;
        var found = await alerts.MoveDeviceAsync(id, async () =>
        {
            await using var conn = await db.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();
            var was = await conn.QuerySingleOrDefaultAsync<(Guid? RoomId, bool Found)>(
                "select room_id, true from devices where id = @id and discovered_at is not null for update", new { id }, tx);
            if (!was.Found || was.RoomId == roomId)
                return (was.Found, false);
            await conn.ExecuteAsync("update devices set room_id = @roomId where id = @id", new { id, roomId }, tx);
            await tx.CommitAsync();
            moved = true;
            return (true, true);
        });
        if (moved)
            await PublishAsync(LiveEventTypes.DeviceChanged, id);
        return found;
    }

    /// <param name="friendlyName">Null to go back to the name the Device announces.</param>
    /// <returns>False when there is no such Device.</returns>
    public Task<bool> RenameAsync(string id, string? friendlyName) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        if (await conn.ExecuteAsync(
                "update devices set friendly_name = @friendlyName where id = @id and discovered_at is not null", new { id, friendlyName }) == 0)
            return false;
        await PublishAsync(LiveEventTypes.DeviceChanged, id);
        return true;
    });

    public async Task<bool> IsDiscoveredAsync(string id)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<bool>("select exists (select 1 from devices where id = @id and discovered_at is not null)", new { id });
    }

    /// <summary>Removes a Device's Room, name and Sensors and stops listing it. It comes back as a new Unassigned Device when it announces again.</summary>
    /// <returns>False when there is no such Device.</returns>
    public Task<bool> ForgetAsync(string id) => OneChangeAtATimeAsync(id, async () =>
    {
        var forgotten = await alerts.ForgetDeviceAsync(id, async () =>
        {
            await using var conn = await db.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();
            // The row and its online state stay: a Device that is still connected won't say "online" again when it next announces.
            if (await conn.ExecuteAsync("""
                    update devices set discovered_at = null, announced_name = null, friendly_name = null, room_id = null
                    where id = @id and discovered_at is not null
                    """, new { id }, tx) == 0)
                return false;
            await conn.ExecuteAsync("delete from sensors where device_id = @id", new { id }, tx);
            await tx.CommitAsync();
            return true;
        });
        if (forgotten)
            events.Publish(LiveEventTypes.DeviceForgotten, new ForgottenDevice(id));
        return forgotten;
    });

    public Task<IReadOnlyList<Device>> ListAsync() => QueryAsync(null);

    /// <summary>Tells the event stream about a change to a Device made outside the registry, such as its Room being deleted.</summary>
    public Task PublishChangedAsync(string id) => OneChangeAtATimeAsync(id, () => PublishAsync(LiveEventTypes.DeviceChanged, id));

    // Each change to a Device and the event announcing it run one at a time. Otherwise two changes could
    // each read the Device back and publish in the opposite order to their writes, leaving the stream's
    // last word on the Device out of date.
    private async Task<T> OneChangeAtATimeAsync<T>(string id, Func<Task<T>> change)
    {
        var gate = _changing.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            return await change();
        }
        finally
        {
            gate.Release();
        }
    }

    private Task OneChangeAtATimeAsync(string id, Func<Task> change) =>
        OneChangeAtATimeAsync(id, async () =>
        {
            await change();
            return true;
        });

    // Every change to a discovered Device goes out on the event stream with the Device as it now is.
    private async Task PublishAsync(string type, string id)
    {
        if ((await QueryAsync(id)).SingleOrDefault() is { } device)
            events.Publish(type, device);
    }

    /// <param name="id">Null for every Device.</param>
    private async Task<IReadOnlyList<Device>> QueryAsync(string? id)
    {
        await using var conn = await db.OpenConnectionAsync();
        var devices = await conn.QueryAsync<DeviceRow>("""
            select id, coalesce(friendly_name, announced_name) as name, room_id as RoomId, online, last_seen_at as LastSeenAt from devices
            where discovered_at is not null and (@id is null or id = @id)
            order by discovered_at, id
            """, new { id });
        var sensors = (await conn.QueryAsync<SensorRow>(
            "select device_id as DeviceId, key from sensors where @id is null or device_id = @id order by position", new { id })).ToLookup(s => s.DeviceId);
        var metrics = (await conn.QueryAsync<MetricRow>("""
            select device_id as DeviceId, sensor_key as SensorKey, key, name, unit, kind, interval_seconds as IntervalSeconds
            from sensor_metrics where @id is null or device_id = @id order by position
            """, new { id })).ToLookup(m => (m.DeviceId, m.SensorKey));

        return devices.Select(d => new Device(
            d.Id, d.Name, d.RoomId, d.Online, AsUtc(d.LastSeenAt),
            sensors[d.Id].Select(s => new Sensor(s.Key,
                metrics[(d.Id, s.Key)].Select(m => new SensorMetric(m.Key, m.Name, m.Unit, KindFromDb(m.Kind), m.IntervalSeconds)).ToList())).ToList()
        )).ToList();
    }

    public enum PlaceResult
    {
        Placed,
        NoSuchDevice,
        NoSuchRoom,
    }

    private static string KindToDb(MetricKind kind) => kind.ToString().ToLowerInvariant();

    private static MetricKind KindFromDb(string kind) => Enum.Parse<MetricKind>(kind, ignoreCase: true);

    private static DateTimeOffset? AsUtc(DateTime? value) =>
        value is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : null;

    private sealed record ForgottenDevice(string Id);

    private sealed record DeviceRow(string Id, string? Name, Guid? RoomId, bool Online, DateTime? LastSeenAt);

    private sealed record SensorRow(string DeviceId, string Key);

    private sealed record MetricRow(string DeviceId, string SensorKey, string Key, string Name, string? Unit, string Kind, int IntervalSeconds);
}
