using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Readings;

public sealed class ReadingStore(NpgsqlDataSource db, LiveEvents events)
{
    public async Task AddAsync(IReadOnlyList<Reading> readings)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            insert into readings (device_id, metric, time, received_at, value, flag)
            values (@DeviceId, @Metric, @Time, @ReceivedAt, @NumericValue, @BooleanValue)
            """,
            readings.Select(r => new
            {
                r.DeviceId,
                r.Metric,
                r.Time,
                r.ReceivedAt,
                NumericValue = r.Value as double?,
                BooleanValue = r.Value as bool?,
            }));
        events.Publish("readings-received", readings);
    }

    /// <summary>The Reading the backend received last for each Metric of each discovered Device.</summary>
    public async Task<IReadOnlyList<Reading>> LatestAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        // A forgotten Device comes back fresh, so Readings from before it was last discovered don't count.
        var rows = await conn.QueryAsync<ReadingRow>("""
            select distinct on (r.device_id, r.metric)
                r.device_id as DeviceId, r.metric, r.time, r.received_at as ReceivedAt, r.value, r.flag
            from readings r
            join devices d on d.id = r.device_id and r.received_at >= d.discovered_at
            order by r.device_id, r.metric, r.received_at desc, r.time desc
            """);
        return rows.Select(r => new Reading(r.DeviceId, r.Metric, (object?)r.Value ?? r.Flag!.Value, AsUtc(r.Time), AsUtc(r.ReceivedAt))).ToList();
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record ReadingRow(string DeviceId, string Metric, DateTime Time, DateTime ReceivedAt, double? Value, bool? Flag);
}
