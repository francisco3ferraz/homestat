using System.Security.Cryptography;
using Dapper;
using Homestat.Api.Devices;
using Npgsql;

namespace Homestat.Api.Firmware;

/// <summary>Starts Rollouts, follows their Test Devices and passes them, and serves the downloads update commands point at.</summary>
public sealed class Rollouts(NpgsqlDataSource db, FirmwareReleaseStore releases, RolloutSettings settings, TimeProvider clock)
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(10);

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
            if (await conn.ExecuteScalarAsync<string?>(
                    "select f.version from rollouts r join firmware_releases f on f.id = r.release_id where r.passed_at is null") is { } inProgress)
                return new StartResult.Refused($"A Rollout of {inProgress} is in progress; only one Rollout runs at a time.");
            if (!testDevice.Online)
                return new StartResult.Refused("That Device is offline, so it would miss the update command.");
            if (testDevice.Firmware is null)
                return new StartResult.Refused("That Device reports no Firmware Release, so it can't show that it took this one.");
            if (testDevice.Firmware == version)
                return new StartResult.Refused($"That Device already runs {version}, so it can't show that it took it.");

            var now = clock.GetUtcNow();
            var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            long rolloutId;
            await using (var tx = await conn.BeginTransactionAsync())
            {
                // Expired tokens are of no more use to anyone.
                await conn.ExecuteAsync("delete from download_tokens where expires_at <= @now", new { now }, tx);
                await conn.ExecuteAsync(
                    "insert into download_tokens (token, device_id, release_id, expires_at) values (@token, @testDeviceId, @releaseId, @expiresAt)",
                    new { token, testDeviceId, releaseId, expiresAt = now + TokenLifetime }, tx);
                rolloutId = await conn.ExecuteScalarAsync<long>(
                    "insert into rollouts (release_id, test_device_id, started_at) values (@releaseId, @testDeviceId, @now) returning id",
                    new { releaseId, testDeviceId, now }, tx);
                await tx.CommitAsync();
            }

            // Sent once the token is stored, as the Device may download as soon as it hears.
            var url = $"{settings.DownloadBaseUrl.AbsoluteUri.TrimEnd('/')}/api/firmware/download/{testDeviceId}/{token}";
            var sent = false;
            try
            {
                sent = await send(testDeviceId, new UpdateCommand(url, sha256));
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
            var rollout = await conn.QuerySingleOrDefaultAsync<(long Id, Guid ReleaseId, string Version, DateTime? OnReleaseSince)?>("""
                select r.id, r.release_id, f.version, r.on_release_since
                from rollouts r join firmware_releases f on f.id = r.release_id
                where r.test_device_id = @id and r.passed_at is null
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
    /// Starts the Rollout in progress's wait again from now, when the backend starts: it heard nothing while it was down,
    /// so it can't tell whether the Test Device dropped offline then.
    /// </summary>
    public async Task RestartWaitAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var restarted = await conn.ExecuteScalarAsync<Guid?>(
                "update rollouts set on_release_since = @now where passed_at is null and on_release_since < @now returning release_id",
                new { now = clock.GetUtcNow() });
            if (restarted is { } releaseId)
                await releases.PublishChangedAsync(releaseId);
        }
        finally
        {
            _changing.Release();
        }
    }

    /// <summary>Passes the Rollout in progress once its Test Device has been online running the Release for the pass duration.</summary>
    public async Task PassDueAsync()
    {
        await _changing.WaitAsync();
        try
        {
            await using var conn = await db.OpenConnectionAsync();
            var wasCurrent = await conn.ExecuteScalarAsync<Guid?>(
                "select release_id from rollouts where passed_at is not null order by passed_at desc, id desc limit 1");
            // It passed when the pass duration ran out, which the check may only notice a moment later.
            var passed = await conn.ExecuteScalarAsync<Guid?>("""
                update rollouts set passed_at = on_release_since + @passAfter
                where passed_at is null and on_release_since <= @due
                returning release_id
                """, new { passAfter = settings.PassAfter, due = clock.GetUtcNow() - settings.PassAfter });
            if (passed is not { } releaseId)
                return;
            await releases.PublishChangedAsync(releaseId);
            if (wasCurrent is { } previous && previous != releaseId)
                await releases.PublishChangedAsync(previous);
        }
        finally
        {
            _changing.Release();
        }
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
}

/// <summary>The update command the contract's ota.schema.json defines.</summary>
public sealed record UpdateCommand(string Url, string Sha256);
