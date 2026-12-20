using System.Collections.Concurrent;
using Dapper;
using Homestat.Api.Alerts;
using Homestat.Api.Contract;
using Homestat.Api.Firmware;
using Homestat.Api.Live;
using Homestat.Api.Notifications;
using Npgsql;

namespace Homestat.Api.Devices;

public sealed class DeviceRegistry(
    NpgsqlDataSource db, LiveEvents events, AlertService alerts, NotificationQueue notifications, Rollouts rollouts, TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _changing = new();

    public Task RecordAnnounceAsync(string id, AnnounceMessage announce, DateTimeOffset now, DateTimeOffset? seenAt) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var wasDiscovered = await conn.ExecuteScalarAsync<bool>(
            "select exists (select 1 from devices where id = @id and discovered_at is not null for update)", new { id }, tx);
        // An announce leaves the online state alone: a Device publishes "online" in the same connection, which marks it.
        await conn.ExecuteAsync("""
            insert into devices (id, announced_name, firmware, discovered_at, last_seen_at) values (@id, @name, @firmware, @now, @seenAt)
            on conflict (id) do update set
                announced_name = excluded.announced_name,
                firmware = excluded.firmware,
                discovered_at = coalesce(devices.discovered_at, excluded.discovered_at),
                last_seen_at = coalesce(excluded.last_seen_at, devices.last_seen_at)
            """, new { id, name = announce.Name, firmware = announce.Firmware, now, seenAt }, tx);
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
        // The broker's replay of a retained announce may date from before an update command, so it can't show the Device
        // went back. A Device that goes back while the backend is down therefore fails its Rollout only when time runs out.
        if (seenAt is { } announcedAt)
            await rollouts.AnnouncedAsync(id, announce.Firmware, announcedAt);
    });

    public Task RecordStatusAsync(string id, bool online, DateTimeOffset? seenAt) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var was = await conn.QuerySingleOrDefaultAsync<(bool Online, DateTime? OfflineSince)?>(
            "select online, offline_since from devices where id = @id for update", new { id }, tx);
        var wasOnline = was?.Online;
        // A replayed "online" for a Device already known to be offline is older than what the backend knows: the
        // Device may have gone quiet without the broker noticing. It is back once it says something now.
        if (online && seenAt is null && was?.OfflineSince is not null)
            return;
        IReadOnlyList<Notification> queued = online ? await ComeBackAsync(conn, tx, id) : [];
        await conn.ExecuteAsync("""
            insert into devices (id, online, last_seen_at, offline_since) values (@id, @online, @seenAt, @offlineSince)
            on conflict (id) do update set
                online = excluded.online,
                last_seen_at = coalesce(excluded.last_seen_at, devices.last_seen_at),
                offline_since = case when excluded.online then null else coalesce(devices.offline_since, excluded.offline_since) end
            """, new { id, online, seenAt, offlineSince = online ? (DateTimeOffset?)null : clock.GetUtcNow() }, tx);
        await tx.CommitAsync();
        notifications.Announce(queued);
        // The broker replays the retained status whenever the backend subscribes, and a Device may repeat it;
        // only a real switch is online or offline, and a repeat changes at most when it was last seen.
        if (wasOnline != online)
            await PublishAsync(online ? LiveEventTypes.DeviceOnline : LiveEventTypes.DeviceOffline, id);
        else if (seenAt is not null)
            await PublishAsync(LiveEventTypes.DeviceChanged, id);
    });

    /// <summary>Records a message from the Device, which shows it is online.</summary>
    public Task RecordSeenAsync(string id, DateTimeOffset seenAt) => OneChangeAtATimeAsync(id, async () =>
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var wasOnline = await conn.ExecuteScalarAsync<bool?>("select online from devices where id = @id for update", new { id }, tx);
        var queued = await ComeBackAsync(conn, tx, id);
        await conn.ExecuteAsync("""
            insert into devices (id, online, last_seen_at) values (@id, true, @seenAt)
            on conflict (id) do update set online = true, last_seen_at = excluded.last_seen_at
            """, new { id, seenAt }, tx);
        await tx.CommitAsync();
        notifications.Announce(queued);
        // The dashboard learns when it was last seen from the Readings themselves, so only coming back is announced.
        if (wasOnline != true)
            await PublishAsync(LiveEventTypes.DeviceOnline, id);
    });

    /// <summary>Marks offline every online Device not heard from since <paramref name="quietSince"/>.</summary>
    public async Task MarkSilentOfflineAsync(DateTimeOffset quietSince)
    {
        const string Quiet = "online and (last_seen_at is null or last_seen_at <= @quietSince)";
        IEnumerable<string> quiet;
        await using (var conn = await db.OpenConnectionAsync())
            quiet = await conn.QueryAsync<string>($"select id from devices where {Quiet}", new { quietSince });
        foreach (var id in quiet)
        {
            await OneChangeAtATimeAsync(id, async () =>
            {
                await using var conn = await db.OpenConnectionAsync();
                // It may have spoken since the list was taken.
                if (await conn.ExecuteAsync(
                        $"update devices set online = false, offline_since = @now where id = @id and {Quiet}",
                        new { id, quietSince, now = clock.GetUtcNow() }) == 1)
                    await PublishAsync(LiveEventTypes.DeviceOffline, id);
            });
        }
    }

    /// <summary>Tells the Admins about each Device that has been offline since <paramref name="offlineSince"/> or earlier, once.</summary>
    public async Task NotifyLongOfflineAsync(DateTimeOffset offlineSince)
    {
        const string LongOffline = "not online and not offline_notified and discovered_at is not null and offline_since <= @offlineSince";
        IEnumerable<string> offline;
        await using (var conn = await db.OpenConnectionAsync())
            offline = await conn.QueryAsync<string>($"select id from devices where {LongOffline}", new { offlineSince });
        foreach (var id in offline)
        {
            await OneChangeAtATimeAsync(id, async () =>
            {
                await using var conn = await db.OpenConnectionAsync();
                await using var tx = await conn.BeginTransactionAsync();
                // It may have come back since the list was taken.
                var since = await conn.ExecuteScalarAsync<DateTime?>(
                    $"select offline_since from devices where id = @id and {LongOffline} for update", new { id, offlineSince }, tx);
                if (since is null)
                    return;
                await conn.ExecuteAsync("update devices set offline_notified = true where id = @id", new { id }, tx);
                var text = OfflineNotificationTexts.Offline(await NotifiedDevice.QueryAsync(conn, tx, id), clock.GetUtcNow() - AsUtc(since)!.Value);
                var queued = await notifications.EnqueueToAdminsAsync(conn, tx, NotificationSubject.DeviceOffline, text, deviceId: id);
                await tx.CommitAsync();
                notifications.Announce(queued);
            });
        }
    }

    /// <summary>
    /// Ends a Device's time offline, in the transaction of the change that marks it online, and queues a Notification
    /// to each Admin if they were told it went offline. Announce them once that commits.
    /// </summary>
    private async Task<IReadOnlyList<Notification>> ComeBackAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string id)
    {
        var was = await conn.QuerySingleOrDefaultAsync<(DateTime? OfflineSince, bool Notified)>(
            "select offline_since, offline_notified from devices where id = @id for update", new { id }, tx);
        if (was.OfflineSince is null)
            return [];
        await conn.ExecuteAsync("update devices set offline_since = null, offline_notified = false where id = @id", new { id }, tx);
        if (!was.Notified)
            return [];
        var text = OfflineNotificationTexts.BackOnline(await NotifiedDevice.QueryAsync(conn, tx, id), clock.GetUtcNow() - AsUtc(was.OfflineSince)!.Value);
        return await notifications.EnqueueToAdminsAsync(conn, tx, NotificationSubject.DeviceOnline, text, deviceId: id);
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
            var now = clock.GetUtcNow();
            await EndPlacementAsync(conn, tx, id, now);
            if (roomId is not null)
                await conn.ExecuteAsync("insert into placements (device_id, room_id, started_at) values (@id, @roomId, @now)", new { id, roomId, now }, tx);
            await tx.CommitAsync();
            moved = true;
            return (true, true);
        });
        if (moved)
            await PublishAsync(LiveEventTypes.DeviceChanged, id);
        return found;
    }

    private static Task EndPlacementAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string id, DateTimeOffset now) =>
        conn.ExecuteAsync("update placements set ended_at = @now where device_id = @id and ended_at is null", new { id, now }, tx);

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
            // The Admins forgot it on purpose, so they aren't told when it comes back.
            if (await conn.ExecuteAsync("""
                    update devices set discovered_at = null, announced_name = null, friendly_name = null, room_id = null, offline_notified = false
                    where id = @id and discovered_at is not null
                    """, new { id }, tx) == 0)
                return false;
            // Ended rather than deleted, so the Room's past survives its Device being replaced.
            await EndPlacementAsync(conn, tx, id, clock.GetUtcNow());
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

    /// <summary>Tells the event stream about each Device that became Outdated, or no longer is, when the Current Release changed.</summary>
    /// <param name="previousVersion">The last Current Release's version; null when there was none.</param>
    public async Task PublishOutdatedChangesAsync(string? previousVersion, string version)
    {
        IEnumerable<string> changed;
        await using (var conn = await db.OpenConnectionAsync())
            changed = await conn.QueryAsync<string>("""
                select id from devices
                where discovered_at is not null and coalesce(firmware <> @previousVersion, false) <> coalesce(firmware <> @version, false)
                """, new { previousVersion, version });
        foreach (var id in changed)
            await PublishChangedAsync(id);
    }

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

    // Every change to a discovered Device goes out on the event stream with the Device as it now is, and to the
    // Rollout in progress, in case it is the Test Device.
    private async Task PublishAsync(string type, string id)
    {
        if ((await QueryAsync(id)).SingleOrDefault() is not { } device)
            return;
        events.Publish(type, device);
        await rollouts.DeviceChangedAsync(device);
    }

    /// <param name="id">Null for every Device.</param>
    private async Task<IReadOnlyList<Device>> QueryAsync(string? id)
    {
        await using var conn = await db.OpenConnectionAsync();
        var devices = await conn.QueryAsync<DeviceRow>($"""
            select d.id, coalesce(d.friendly_name, d.announced_name) as name, d.room_id as RoomId, d.online, d.last_seen_at as LastSeenAt, d.firmware,
                coalesce(d.firmware <> current_release.version, false) as Outdated
            from devices d
            left join {FirmwareReleaseStore.CurrentRelease} current_release on true
            where d.discovered_at is not null and (@id is null or d.id = @id)
            order by d.discovered_at, d.id
            """, new { id });
        var sensors = (await conn.QueryAsync<SensorRow>(
            "select device_id as DeviceId, key from sensors where @id is null or device_id = @id order by position", new { id })).ToLookup(s => s.DeviceId);
        var metrics = (await conn.QueryAsync<MetricRow>("""
            select device_id as DeviceId, sensor_key as SensorKey, key, name, unit, kind, interval_seconds as IntervalSeconds
            from sensor_metrics where @id is null or device_id = @id order by position
            """, new { id })).ToLookup(m => (m.DeviceId, m.SensorKey));

        return devices.Select(d => new Device(
            d.Id, d.Name, d.RoomId, d.Online, AsUtc(d.LastSeenAt), d.Firmware, d.Outdated,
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

    private sealed record DeviceRow(string Id, string? Name, Guid? RoomId, bool Online, DateTime? LastSeenAt, string? Firmware, bool Outdated);

    private sealed record SensorRow(string DeviceId, string Key);

    private sealed record MetricRow(string DeviceId, string SensorKey, string Key, string Name, string? Unit, string Kind, int IntervalSeconds);
}
