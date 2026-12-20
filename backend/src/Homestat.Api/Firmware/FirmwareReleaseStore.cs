using System.Security.Cryptography;
using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Firmware;

public sealed class FirmwareReleaseStore(NpgsqlDataSource db, LiveEvents events, TimeProvider clock)
{
    /// <summary>A subquery giving the Current Release's id, version and sha256, or no row before any Rollout has passed.</summary>
    public const string CurrentRelease = """
        (select f.id, f.version, f.sha256 from rollouts r join firmware_releases f on f.id = r.release_id
         where r.passed_at is not null order by r.passed_at desc, r.id desc limit 1)
        """;

    public Task<IReadOnlyList<FirmwareRelease>> ListAsync() => QueryAsync(null);

    public async Task<FirmwareRelease?> GetAsync(Guid id) => (await QueryAsync(id)).SingleOrDefault();

    /// <returns>The new Release, or null when one with that version is already uploaded.</returns>
    public async Task<FirmwareRelease?> UploadAsync(string version, byte[] image)
    {
        Guid id;
        await using (var conn = await db.OpenConnectionAsync())
        {
            try
            {
                id = await conn.ExecuteScalarAsync<Guid>(
                    "insert into firmware_releases (version, sha256, image, uploaded_at) values (@version, @sha256, @image, @uploadedAt) returning id",
                    new { version, sha256 = Convert.ToHexStringLower(SHA256.HashData(image)), image, uploadedAt = clock.GetUtcNow() });
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return null;
            }
        }
        var release = (await GetAsync(id))!;
        events.Publish(LiveEventTypes.FirmwareReleaseUploaded, release);
        return release;
    }

    /// <summary>Tells the event stream about a change to a Release's Rollout or to whether it is the Current Release.</summary>
    public async Task PublishChangedAsync(Guid id) => events.Publish(LiveEventTypes.FirmwareReleaseChanged, (await GetAsync(id))!);

    /// <param name="id">Null for every Release.</param>
    private async Task<IReadOnlyList<FirmwareRelease>> QueryAsync(Guid? id)
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<Row>($"""
            select f.id, f.version, f.sha256, f.uploaded_at as UploadedAt,
                r.test_device_id as TestDeviceId, r.started_at as StartedAt, r.on_release_since as OnReleaseSince, r.passed_at as PassedAt,
                r.failed_at as FailedAt, r.went_back_to as WentBackTo,
                coalesce(f.id = current_release.id, false) as Current
            from firmware_releases f
            left join lateral (select * from rollouts where release_id = f.id order by id desc limit 1) r on true
            left join {CurrentRelease} current_release on true
            where @id is null or f.id = @id
            order by f.uploaded_at desc, f.id
            """, new { id });
        return rows.Select(r => r.ToRelease()).ToList();
    }

    private sealed record Row(
        Guid Id, string Version, string Sha256, DateTime UploadedAt,
        string? TestDeviceId, DateTime? StartedAt, DateTime? OnReleaseSince, DateTime? PassedAt, DateTime? FailedAt, string? WentBackTo, bool Current)
    {
        public FirmwareRelease ToRelease()
        {
            var rollout = TestDeviceId is null
                ? null
                : new Rollout(TestDeviceId, Utc(StartedAt!.Value), Utc(OnReleaseSince), Utc(PassedAt), Utc(FailedAt), WentBackTo);
            var state = rollout switch
            {
                null => FirmwareReleaseState.NeverRolledOut,
                { FailedAt: not null } => FirmwareReleaseState.Failed,
                { PassedAt: null } => FirmwareReleaseState.RolloutInProgress,
                _ => FirmwareReleaseState.Passed,
            };
            return new FirmwareRelease(Id, Version, Sha256, Utc(UploadedAt), state, Current, rollout);
        }

        private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

        private static DateTimeOffset? Utc(DateTime? value) => value is { } v ? Utc(v) : null;
    }
}
