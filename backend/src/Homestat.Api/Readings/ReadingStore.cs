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
        return rows.Select(r => new Reading(r.DeviceId, r.Metric, (object?)r.NumericValue ?? r.BooleanValue!.Value, AsUtc(r.Time), AsUtc(r.ReceivedAt))).ToList();
    }

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record ReadingRow(string DeviceId, string Metric, DateTime Time, DateTime ReceivedAt, double? NumericValue, bool? BooleanValue);
}
