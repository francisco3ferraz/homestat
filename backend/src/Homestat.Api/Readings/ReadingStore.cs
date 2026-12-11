using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Readings;

public sealed class ReadingStore(NpgsqlDataSource db, LiveEvents events)
{
    /// <param name="readings">The Readings of one readings message, so all from one Device.</param>
    /// <param name="held">Metrics whose Readings are kept but held back from being shown, because of a Metric Conflict.</param>
    public async Task AddAsync(IReadOnlyList<Reading> readings, IReadOnlySet<string> held)
    {
        await using var conn = await db.OpenConnectionAsync();
        await conn.ExecuteAsync("""
            insert into readings (device_id, metric, time, received_at, numeric_value, boolean_value, held)
            values (@DeviceId, @Metric, @Time, @ReceivedAt, @NumericValue, @BooleanValue, @Held)
            """,
            readings.Select(r => new
            {
                r.DeviceId,
                r.Metric,
                r.Time,
                r.ReceivedAt,
                NumericValue = r.Value as double?,
                BooleanValue = r.Value as bool?,
                Held = held.Contains(r.Metric),
            }));
        // Undiscovered Devices aren't shown, so their Readings are kept but not streamed.
        var discovered = await conn.ExecuteScalarAsync<bool>(
            "select exists (select 1 from devices where id = @id and discovered_at is not null)", new { id = readings[0].DeviceId });
        var shown = readings.Where(r => !held.Contains(r.Metric)).ToList();
        if (discovered && shown.Count > 0)
            events.Publish(LiveEventTypes.ReadingsReceived, shown);
    }

    /// <summary>The Reading the backend received last for each Metric of each discovered Device.</summary>
    public async Task<IReadOnlyList<Reading>> LatestAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        // A forgotten Device comes back fresh, so Readings from before it was last discovered don't count.
        var rows = await conn.QueryAsync<ReadingRow>("""
            select distinct on (r.device_id, r.metric)
                r.device_id as DeviceId, r.metric, r.time, r.received_at as ReceivedAt, r.numeric_value as NumericValue, r.boolean_value as BooleanValue
            from readings r
            join devices d on d.id = r.device_id and r.received_at >= d.discovered_at
            where not r.held
            order by r.device_id, r.metric, r.received_at desc, r.time desc
            """);
        return rows.Select(ToReading).ToList();
    }

    /// <summary>Raw Readings are dropped once the backend received them this long ago; their hourly summaries are kept.</summary>
    public static readonly TimeSpan RawRetention = TimeSpan.FromDays(30);

    // Longer ranges hold too many Readings to chart one by one.
    private static readonly TimeSpan LongestRawRange = TimeSpan.FromHours(24);

    /// <summary>
    /// The Readings of one Metric on one Device from <paramref name="from"/> up to <paramref name="to"/>: raw for a short, recent range,
    /// otherwise by hour. Null if the Device isn't discovered.
    /// </summary>
    public async Task<ReadingHistory?> HistoryAsync(string deviceId, string metric, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now)
    {
        await using var conn = await db.OpenConnectionAsync();
        var discoveredAt = await conn.ExecuteScalarAsync<DateTime?>("select discovered_at from devices where id = @deviceId", new { deviceId });
        if (discoveredAt is null)
            return null;

        if (to - from <= LongestRawRange && from >= now - RawRetention)
        {
            // A forgotten Device comes back fresh, so Readings from before it was last discovered don't count.
            var rows = await conn.QueryAsync<ReadingRow>("""
                select r.device_id as DeviceId, r.metric, r.time, r.received_at as ReceivedAt, r.numeric_value as NumericValue, r.boolean_value as BooleanValue
                from readings r
                where r.device_id = @deviceId and r.metric = @metric and not r.held
                    and r.time >= @from and r.time < @to and r.received_at >= @discoveredAt
                order by r.time, r.received_at
                """, new { deviceId, metric, from, to, discoveredAt });
            return new ReadingHistory(HistoryResolution.Raw, rows.Select(ToReading).ToList(), []);
        }

        // An hour that started before the Device was last discovered still counts, so its first Readings aren't lost.
        var hours = await conn.QueryAsync<HourRow>("""
            select hour, min, avg, max
            from readings_hourly
            where device_id = @deviceId and metric = @metric
                and hour > @from - interval '1 hour' and hour < @to and hour > @discoveredAt - interval '1 hour'
            order by hour
            """, new { deviceId, metric, from, to, discoveredAt });
        return new ReadingHistory(HistoryResolution.Hourly, [], hours.Select(h => new HourlySummary(AsUtc(h.Hour), h.Min, h.Avg, h.Max)).ToList());
    }

    private static Reading ToReading(ReadingRow r) =>
        new(r.DeviceId, r.Metric, (object?)r.NumericValue ?? r.BooleanValue!.Value, AsUtc(r.Time), AsUtc(r.ReceivedAt));

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record ReadingRow(string DeviceId, string Metric, DateTime Time, DateTime ReceivedAt, double? NumericValue, bool? BooleanValue);

    private sealed record HourRow(DateTime Hour, double Min, double Avg, double Max);
}
