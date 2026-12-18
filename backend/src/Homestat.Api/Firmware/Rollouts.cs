using System.Security.Cryptography;
using Dapper;
using Homestat.Api.Devices;
using Homestat.Api.Notifications;
using Npgsql;

namespace Homestat.Api.Firmware;

/// <summary>
/// Starts Rollouts, follows their Test Devices, passes or fails them, updates Outdated Devices once one has passed, and
/// serves the downloads update commands point at.
/// </summary>
public sealed class Rollouts(
    NpgsqlDataSource db, FirmwareReleaseStore releases, NotificationQueue notifications, RolloutSettings settings, TimeProvider clock)
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);

    private const string InProgress = "r.passed_at is null and r.failed_at is null";

    private const string Offline = "That Device is offline, so it would miss the update command.";

    // Every change to a Rollout and the event announcing it run one at a time, so the stream's last word on a Release
    // is never out of date.
    private readonly SemaphoreSlim _changing = new(1, 1);

    /// <param name="send">
    /// Publishes an update command to a Device; false when the broker can't be reached. A delegate because the MQTT
    /// client depends, through ingestion and the Device registry, on this class.
    /// </param>
    public async Task<StartResult> StartAsync(Guid releaseId, string testDeviceId, Func<string, UpdateCommand, Task<bool>> send)
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var release = await conn.QuerySingleOrDefaultAsync<(string Version, string Sha256)?>(
                "select version, sha256 from firmware_releases where id = @releaseId", new { releaseId });
            if (release is not var (version, sha256))
                return new StartResult.NoSuchRelease();
            var device = await conn.QuerySingleOrDefaultAsync<(bool Online, string? Firmware)?>(
                "select online, firmware from devices where id = @testDeviceId and discovered_at is not null", new { testDeviceId });
            if (device is not { } testDevice)
                return new StartResult.NoSuchDevice();
            if (await InProgressVersionAsync(conn) is { } inProgress)
                return new StartResult.Refused($"A Rollout of {inProgress} is in progress; only one Rollout runs at a time.");
            if (await conn.ExecuteScalarAsync<bool>(
                    "select exists (select 1 from rollouts where release_id = @releaseId and failed_at is not null)", new { releaseId }))
                return new StartResult.Refused($"Firmware Release {version} failed its Rollout, so it can never be rolled out again. Upload a fixed build.");
            // If it failed this time, the Release every Device should be running would be one known to be bad.
            if (await conn.ExecuteScalarAsync<Guid?>($"select id from {FirmwareReleaseStore.CurrentRelease} current_release") == releaseId)
                return new StartResult.Refused($"Firmware Release {version} is already the Current Release; update the Outdated Devices to it instead.");
            if (!testDevice.Online)
                return new StartResult.Refused(Offline);
            if (testDevice.Firmware is null)
                return new StartResult.Refused("That Device reports no Firmware Release, so it can't show that it took this one.");
            if (testDevice.Firmware == version)
                return new StartResult.Refused($"That Device already runs {version}, so it can't show that it took it.");

            var now = clock.GetUtcNow();
            string token;
            UpdateCommand command;
            long rolloutId;
            await using (var tx = await conn.BeginTransactionAsync())
            {
                (token, command) = await IssueCommandAsync(conn, tx, testDeviceId, releaseId, sha256, now);
                rolloutId = await conn.ExecuteScalarAsync<long>(
                    "insert into rollouts (release_id, test_device_id, started_at, fail_wait_since) values (@releaseId, @testDeviceId, @now, @now) returning id",
                    new { releaseId, testDeviceId, now }, tx);
                await tx.CommitAsync();
            }

            // Sent once the token is stored, as the Device may download as soon as it hears.
            var sent = false;
            try
            {
                sent = await send(testDeviceId, command);
            }
            finally
            {
                // Also when the request is cancelled mid-send: a Rollout left with no command would block every other.
                if (!sent)
                    await conn.ExecuteAsync("delete from rollouts where id = @rolloutId; delete from download_tokens where token = @token", new { rolloutId, token });
            }
            if (!sent)
                return new StartResult.BrokerUnreachable();
            await releases.PublishChangedAsync(releaseId);
            return new StartResult.Started((await releases.GetAsync(releaseId))!);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Sends one online Outdated Device the Current Release's update command.</summary>
    /// <param name="send">As <see cref="StartAsync"/> takes it.</param>
    public async Task<UpdateResult> UpdateDeviceAsync(string deviceId, Func<string, UpdateCommand, Task<bool>> send)
    {
        // Held until it is sent, so no Rollout starts in between.
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var device = await conn.QuerySingleOrDefaultAsync<(bool Online, string? Firmware)?>(
                "select online, firmware from devices where id = @deviceId and discovered_at is not null", new { deviceId });
            if (device is not var (online, firmware))
                return new UpdateResult.NoSuchDevice();
            var (refusal, current) = await ReleaseToUpdateToAsync(conn);
            if (current is null)
                return new UpdateResult.Refused(refusal!);
            if (!online)
                return new UpdateResult.Refused(Offline);
            if (firmware is null)
                return new UpdateResult.Refused("That Device reports no Firmware Release, so it can't be updated from here.");
            if (firmware == current.Version)
                return new UpdateResult.Refused($"That Device already runs the Current Release, {current.Version}.");
            return await SendUpdatesAsync(conn, [deviceId], current, send);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Sends every online Outdated Device the Current Release's update command.</summary>
    /// <param name="send">As <see cref="StartAsync"/> takes it.</param>
    public async Task<UpdateResult> UpdateOutdatedDevicesAsync(Func<string, UpdateCommand, Task<bool>> send)
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var (refusal, current) = await ReleaseToUpdateToAsync(conn);
            if (current is null)
                return new UpdateResult.Refused(refusal!);
            var outdated = await conn.QueryAsync<string>(
                "select id from devices where discovered_at is not null and online and firmware <> @version", new { version = current.Version });
            return await SendUpdatesAsync(conn, outdated, current, send);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <returns>The Current Release, or why no Device can be updated to it now.</returns>
    private static async Task<(string? Refusal, ReleaseToSend? Current)> ReleaseToUpdateToAsync(NpgsqlConnection conn)
    {
        if (await InProgressVersionAsync(conn) is { } inProgress)
            return ($"A Rollout of {inProgress} is in progress; no other Device can be updated until it ends.", null);
        var current = await conn.QuerySingleOrDefaultAsync<ReleaseToSend>(
            $"select id, version, sha256 from {FirmwareReleaseStore.CurrentRelease} current_release");
        return current is null ? ("There is no Current Release to update to; a Rollout has to pass first.", null) : (null, current);
    }

    private async Task<UpdateResult> SendUpdatesAsync(
        NpgsqlConnection conn, IEnumerable<string> deviceIds, ReleaseToSend release, Func<string, UpdateCommand, Task<bool>> send)
    {
        var commands = new List<(string DeviceId, UpdateCommand Command)>();
        await using (var tx = await conn.BeginTransactionAsync())
        {
            foreach (var deviceId in deviceIds)
                commands.Add((deviceId, (await IssueCommandAsync(conn, tx, deviceId, release.Id, release.Sha256, clock.GetUtcNow())).Command));
            await tx.CommitAsync();
        }
        foreach (var (deviceId, command) in commands)
            if (!await send(deviceId, command))
                return new UpdateResult.BrokerUnreachable();
        return new UpdateResult.Sent();
    }

    private static Task<string?> InProgressVersionAsync(NpgsqlConnection conn) => conn.ExecuteScalarAsync<string?>(
        $"select f.version from rollouts r join firmware_releases f on f.id = r.release_id where {InProgress}");

    /// <summary>Makes a Device's update command for a Release, with a new one-time token. Send it once the transaction commits.</summary>
    private async Task<(string Token, UpdateCommand Command)> IssueCommandAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string deviceId, Guid releaseId, string sha256, DateTimeOffset now)
    {
        // Expired tokens are of no more use to anyone.
        await conn.ExecuteAsync("delete from download_tokens where expires_at <= @now", new { now }, tx);
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        await conn.ExecuteAsync(
            "insert into download_tokens (token, device_id, release_id, expires_at) values (@token, @deviceId, @releaseId, @expiresAt)",
            new { token, deviceId, releaseId, expiresAt = now + TokenLifetime }, tx);
        return (token, new UpdateCommand($"{settings.DownloadBaseUrl.AbsoluteUri.TrimEnd('/')}/api/firmware/download/{deviceId}/{token}", sha256));
    }

    /// <summary>
    /// Follows a change to a Device that may be a Rollout's Test Device: the wait to pass starts when it is online running
    /// the Release, and ends when it no longer is.
    /// </summary>
    public async Task DeviceChangedAsync(Device device)
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var rollout = await conn.QuerySingleOrDefaultAsync<(long Id, Guid ReleaseId, string Version, DateTime? OnReleaseSince)?>($"""
                select r.id, r.release_id, f.version, r.on_release_since
                from rollouts r join firmware_releases f on f.id = r.release_id
                where r.test_device_id = @id and {InProgress}
                """, new { id = device.Id });
            if (rollout is not { } r)
                return;
            var onRelease = device.Online && device.Firmware == r.Version;
            if (onRelease == (r.OnReleaseSince is not null))
                return;
            await conn.ExecuteAsync("update rollouts set on_release_since = @since where id = @id",
                new { id = r.Id, since = onRelease ? clock.GetUtcNow() : (DateTimeOffset?)null });
            await releases.PublishChangedAsync(r.ReleaseId);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>
    /// Fails the Test Device's Rollout in progress when the Device, announcing at <paramref name="announcedAt"/>, says it
    /// runs another version than the Release's: it went back to its old firmware.
    /// </summary>
    /// <param name="firmware">The version it announced; null when it doesn't say, which shows nothing.</param>
    public async Task AnnouncedAsync(string deviceId, string? firmware, DateTimeOffset announcedAt)
    {
        if (firmware is null)
            return;
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            // An announce made before the command, and only handled after it, still shows the old version.
            var rollout = await conn.QuerySingleOrDefaultAsync<(long Id, Guid ReleaseId, string Version)?>($"""
                select r.id, r.release_id, f.version
                from rollouts r join firmware_releases f on f.id = r.release_id
                where r.test_device_id = @deviceId and {InProgress} and r.started_at <= @announcedAt
                """, new { deviceId, announcedAt });
            if (rollout is not { } r || firmware == r.Version)
                return;
            await FailAsync(conn, r.Id, r.ReleaseId, clock.GetUtcNow(), firmware,
                testDevice => RolloutNotificationTexts.WentBack(r.Version, testDevice, firmware));
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>
    /// Starts the Rollout in progress's waits again from now, when the backend starts: it heard nothing while it was down,
    /// so it can't tell whether the Test Device dropped offline then, nor give it the time to come back on the Release.
    /// </summary>
    public async Task RestartWaitAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var now = clock.GetUtcNow();
            await conn.ExecuteAsync($"update rollouts r set fail_wait_since = @now where {InProgress} and fail_wait_since < @now", new { now });
            var restarted = await conn.ExecuteScalarAsync<Guid?>(
                $"update rollouts r set on_release_since = @now where {InProgress} and on_release_since < @now returning release_id", new { now });
            if (restarted is { } releaseId)
                await releases.PublishChangedAsync(releaseId);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>
    /// Passes the Rollout in progress once its Test Device has been online running the Release for the pass duration,
    /// unless the fail duration ran out first.
    /// </summary>
    /// <returns>
    /// The version of the Current Release before it passed (null when there was none) and the one it made current, or null
    /// when none passed. Which Devices are Outdated follows from it.
    /// </returns>
    public async Task<(string? Previous, string Current)?> PassDueAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var wasCurrent = await conn.QuerySingleOrDefaultAsync<(Guid Id, string Version)?>(
                $"select id, version from {FirmwareReleaseStore.CurrentRelease} current_release");
            // It passed when the pass duration ran out, which the check may only notice a moment later.
            var passed = await conn.QuerySingleOrDefaultAsync<(Guid Id, string Version)?>($"""
                update rollouts r set passed_at = on_release_since + @passAfter
                from firmware_releases f
                where f.id = r.release_id and {InProgress} and on_release_since <= @due and on_release_since + @passAfter <= fail_wait_since + @failAfter
                returning f.id, f.version
                """, new { passAfter = settings.PassAfter, failAfter = settings.FailAfter, due = clock.GetUtcNow() - settings.PassAfter });
            if (passed is not { } current)
                return null;
            await releases.PublishChangedAsync(current.Id);
            if (wasCurrent is { } previous && previous.Id != current.Id)
                await releases.PublishChangedAsync(previous.Id);
            return (wasCurrent?.Version, current.Version);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Fails the Rollout in progress once the fail duration has run out without it passing.</summary>
    public async Task FailDueAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var rollout = await conn.QuerySingleOrDefaultAsync<(long Id, Guid ReleaseId, string Version, DateTime FailWaitSince)?>($"""
                select r.id, r.release_id, f.version, r.fail_wait_since
                from rollouts r join firmware_releases f on f.id = r.release_id
                where {InProgress} and r.fail_wait_since <= @due
                """, new { due = clock.GetUtcNow() - settings.FailAfter });
            if (rollout is not { } r)
                return;
            // It failed when the fail duration ran out, which the check may only notice a moment later.
            var failedAt = new DateTimeOffset(DateTime.SpecifyKind(r.FailWaitSince, DateTimeKind.Utc)) + settings.FailAfter;
            await FailAsync(conn, r.Id, r.ReleaseId, failedAt, wentBackTo: null,
                testDevice => RolloutNotificationTexts.DidNotPass(r.Version, testDevice, settings.FailAfter));
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Records a Rollout's failure, tells every Admin why, and announces the change.</summary>
    /// <param name="wentBackTo">The version its Test Device went back to; null when it didn't pass in time.</param>
    private async Task FailAsync(
        NpgsqlConnection conn, long rolloutId, Guid releaseId, DateTimeOffset failedAt, string? wentBackTo, Func<NotifiedDevice, string> text)
    {
        IReadOnlyList<Notification> queued;
        await using (var tx = await conn.BeginTransactionAsync())
        {
            var testDeviceId = await conn.ExecuteScalarAsync<string>("""
                update rollouts set failed_at = @failedAt, went_back_to = @wentBackTo
                where id = @rolloutId
                returning test_device_id
                """, new { rolloutId, failedAt, wentBackTo }, tx);
            queued = await notifications.EnqueueToAdminsAsync(
                conn, tx, NotificationSubject.RolloutFailed, text(await NotifiedDevice.QueryAsync(conn, tx, testDeviceId!)));
            await tx.CommitAsync();
        }
        notifications.Announce(queued);
        await releases.PublishChangedAsync(releaseId);
    }

    /// <summary>Uses up a download token.</summary>
    /// <returns>The image of the Release it was issued for, or null when the token isn't one issued to that Device, was used or has expired.</returns>
    public async Task<byte[]?> DownloadAsync(string deviceId, string token)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.QuerySingleOrDefaultAsync<byte[]>("""
            with used as (
                delete from download_tokens where token = @token and device_id = @deviceId and expires_at > @now returning release_id
            )
            select f.image from firmware_releases f join used on used.release_id = f.id
            """, new { token, deviceId, now = clock.GetUtcNow() });
    }

    public abstract record StartResult
    {
        public sealed record Started(FirmwareRelease Release) : StartResult;

        public sealed record NoSuchRelease : StartResult;

        public sealed record NoSuchDevice : StartResult;

        public sealed record Refused(string Reason) : StartResult;

        public sealed record BrokerUnreachable : StartResult;
    }

    public abstract record UpdateResult
    {
        public sealed record Sent : UpdateResult;

        public sealed record NoSuchDevice : UpdateResult;

        public sealed record Refused(string Reason) : UpdateResult;

        public sealed record BrokerUnreachable : UpdateResult;
    }

    private sealed record ReleaseToSend(Guid Id, string Version, string Sha256);
}

/// <summary>The update command the contract's ota.schema.json defines.</summary>
public sealed record UpdateCommand(string Url, string Sha256);
