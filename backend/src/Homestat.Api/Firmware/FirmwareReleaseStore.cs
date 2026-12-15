using System.Security.Cryptography;
using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Firmware;

public sealed class FirmwareReleaseStore(NpgsqlDataSource db, LiveEvents events, TimeProvider clock)
{
    private const string Columns = "id, version, sha256, uploaded_at as uploadedAt";

    public async Task<IReadOnlyList<FirmwareRelease>> ListAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<Row>($"select {Columns} from firmware_releases order by uploaded_at desc, id");
        return rows.Select(r => r.ToRelease()).ToList();
    }

    /// <returns>The new Release, or null when one with that version is already uploaded.</returns>
    public async Task<FirmwareRelease?> UploadAsync(string version, byte[] image)
    {
        await using var conn = await db.OpenConnectionAsync();
        try
        {
            var row = await conn.QuerySingleAsync<Row>(
                $"insert into firmware_releases (version, sha256, image, uploaded_at) values (@version, @sha256, @image, @uploadedAt) returning {Columns}",
                new { version, sha256 = Convert.ToHexStringLower(SHA256.HashData(image)), image, uploadedAt = clock.GetUtcNow() });
            var release = row.ToRelease();
            events.Publish(LiveEventTypes.FirmwareReleaseUploaded, release);
            return release;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }
    }

    private sealed record Row(Guid Id, string Version, string Sha256, DateTime UploadedAt)
    {
        public FirmwareRelease ToRelease() => new(Id, Version, Sha256, new DateTimeOffset(UploadedAt, TimeSpan.Zero), FirmwareReleaseState.NeverRolledOut);
    }
}
