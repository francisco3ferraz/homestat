using Dapper;
using Homestat.Api.Contract;
using Npgsql;

namespace Homestat.Api.Devices;

public sealed class DeviceRegistry(NpgsqlDataSource db)
{
    /// <param name="seenAt">Null when the broker is replaying a retained announce rather than the Device announcing now.</param>
    public async Task RecordAnnounceAsync(string id, AnnounceMessage announce, DateTimeOffset now, DateTimeOffset? seenAt)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        if (seenAt is null)
        {
            if (await conn.ExecuteScalarAsync<bool>("select exists (select 1 from forgotten_devices where id = @id)", new { id }, tx))
                return;
        }
        else
        {
            await conn.ExecuteAsync("delete from forgotten_devices where id = @id", new { id }, tx);
        }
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
    }

    public async Task RecordStatusAsync(string id, bool online, DateTimeOffset? seenAt)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            insert into devices (id, online, last_seen_at) values (@id, @online, @seenAt)
            on conflict (id) do update set
                online = excluded.online,
                last_seen_at = coalesce(excluded.last_seen_at, devices.last_seen_at)
            """, new { id, online, seenAt });
    }

    public async Task RecordSeenAsync(string id, DateTimeOffset seenAt)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            insert into devices (id, last_seen_at) values (@id, @seenAt)
            on conflict (id) do update set last_seen_at = excluded.last_seen_at
            """, new { id, seenAt });
    }

    public async Task<PlaceResult> PlaceAsync(string id, Guid roomId)
    {
        await using var conn = await db.OpenConnectionAsync();
        try
        {
            var placed = await conn.ExecuteAsync(
                "update devices set room_id = @roomId where id = @id and discovered_at is not null", new { id, roomId });
            return placed > 0 ? PlaceResult.Placed : PlaceResult.NoSuchDevice;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return PlaceResult.NoSuchRoom;
        }
    }

    /// <returns>False when there is no such Device.</returns>
    public async Task<bool> UnplaceAsync(string id)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.ExecuteAsync(
            "update devices set room_id = null where id = @id and discovered_at is not null", new { id }) > 0;
    }

    /// <param name="friendlyName">Null to go back to the name the Device announces.</param>
    /// <returns>False when there is no such Device.</returns>
    public async Task<bool> RenameAsync(string id, string? friendlyName)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.ExecuteAsync(
            "update devices set friendly_name = @friendlyName where id = @id and discovered_at is not null", new { id, friendlyName }) > 0;
    }

    /// <summary>Removes a Device with its Room, name and Sensors. It comes back as a new Unassigned Device if it announces again.</summary>
    /// <returns>False when there is no such Device.</returns>
    public async Task<bool> ForgetAsync(string id)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        // The row and its online state stay: a Device that is still connected won't say "online" again when it next announces.
        var forgotten = await conn.ExecuteAsync("""
            update devices set discovered_at = null, announced_name = null, friendly_name = null, room_id = null
            where id = @id and discovered_at is not null
            """, new { id }, tx);
        if (forgotten == 0)
            return false;
        await conn.ExecuteAsync("delete from sensors where device_id = @id", new { id }, tx);
        await conn.ExecuteAsync("insert into forgotten_devices (id) values (@id) on conflict do nothing", new { id }, tx);
        await tx.CommitAsync();
        return true;
    }

    public async Task<IReadOnlyList<Device>> ListAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        var devices = await conn.QueryAsync<DeviceRow>("""
            select id, coalesce(friendly_name, announced_name) as name, room_id as RoomId, online, last_seen_at as LastSeenAt from devices
            where discovered_at is not null
            order by discovered_at, id
            """);
        var sensors = (await conn.QueryAsync<SensorRow>(
            "select device_id as DeviceId, key from sensors order by position")).ToLookup(s => s.DeviceId);
        var metrics = (await conn.QueryAsync<MetricRow>("""
            select device_id as DeviceId, sensor_key as SensorKey, key, name, unit, kind, interval_seconds as IntervalSeconds
            from sensor_metrics order by position
            """)).ToLookup(m => (m.DeviceId, m.SensorKey));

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

    private sealed record DeviceRow(string Id, string? Name, Guid? RoomId, bool Online, DateTime? LastSeenAt);

    private sealed record SensorRow(string DeviceId, string Key);

    private sealed record MetricRow(string DeviceId, string SensorKey, string Key, string Name, string? Unit, string Kind, int IntervalSeconds);
}
