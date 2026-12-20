using System.Globalization;
using Dapper;
using Homestat.Api.Rooms;
using Npgsql;

namespace Homestat.Api.Comparisons;

public sealed class ComparisonStore(NpgsqlDataSource db, HomeTimezone timezone, TimeProvider clock)
{
    private const string MonthFormat = "yyyy-MM";

    // Each hour of a Metric with the Room it counts for, by the home's clock.
    // An hour in which a Device moved can't be split, so it counts for the Room the Device was in when the hour began.
    // Readings from before a Metric Conflict may be in a different unit from the one the Metric ends up with, so they
    // are left out while it is open.
    private const string RoomHours = """
        with room_hours as (
            select p.room_id, h.hour at time zone @timezone as hour, h.min, h.avg, h.max
            from placements p
            join readings_hourly h on h.device_id = p.device_id and h.hour >= p.started_at and (p.ended_at is null or h.hour < p.ended_at)
            where h.metric = @metric
                and not exists (select 1 from metric_conflicts c where c.device_id = p.device_id and c.metric = @metric))
        """;

    /// <returns>Null when there is no such Metric.</returns>
    public async Task<ComparisonOptions?> OptionsAsync(string metric)
    {
        await using var conn = await db.OpenConnectionAsync();
        if (!await MetricExistsAsync(conn, metric))
            return null;
        var rooms = await conn.QueryAsync<Room>($"""
            {RoomHours}
            select r.id, r.name
            from rooms r
            where exists (select 1 from room_hours h where h.room_id = r.id)
            order by lower(r.name), r.id
            """, new { metric, timezone = timezone.Zone.Id });
        var months = await conn.QueryAsync<PeriodOption>($"""
            {RoomHours}
            select to_char(hour, 'YYYY-MM') as Period, bool_or(hour < @today) as HasCompletedDay
            from room_hours
            group by 1
            order by 1 desc
            """, new { metric, timezone = timezone.Zone.Id, today = Today().ToDateTime(TimeOnly.MinValue) });
        return new ComparisonOptions(rooms.ToList(), months.ToList());
    }

    /// <summary>Reads a month such as "2026-12" into its first day. Null when it isn't one, or hasn't started in the home yet.</summary>
    public DateOnly? StartedMonth(string month) =>
        DateOnly.TryParseExact(month, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) && start <= Today() ? start : null;

    /// <param name="months">The first day of each month to compare.</param>
    /// <returns>Null when there is no such Metric, or no such Room for one of the IDs.</returns>
    public async Task<Comparison?> CompareAsync(string metric, IReadOnlyList<Guid> roomIds, IReadOnlyList<DateOnly> months)
    {
        await using var conn = await db.OpenConnectionAsync();
        if (!await MetricExistsAsync(conn, metric))
            return null;
        var ids = roomIds.Distinct().ToArray();
        var rooms = (await conn.QueryAsync<Room>("select id, name from rooms where id = any(@ids) order by lower(name), id", new { ids })).ToList();
        if (rooms.Count != ids.Length)
            return null;

        var today = Today();
        var starts = months.OrderDescending().ToArray();
        // Only the latest can be unfinished.
        int? firstDays = starts[0].AddMonths(1) > today ? today.DayNumber - starts[0].DayNumber : null;
        var periods = starts.Select(start =>
        {
            var length = start.AddMonths(1).DayNumber - start.DayNumber;
            return (Start: start, Length: length, Completed: Math.Min(length, today.DayNumber - start.DayNumber), Days: Math.Min(length, firstDays ?? length));
        }).ToList();
        var parameters = new
        {
            metric,
            timezone = timezone.Zone.Id,
            ids,
            starts,
            figureEnds = periods.Select(p => p.Start.AddDays(p.Days)).ToArray(),
            pointEnds = periods.Select(p => p.Start.AddDays(p.Completed)).ToArray(),
        };
        // Averaging the points instead would count an hour of a day with few of them for more.
        var figures = (await conn.QueryAsync<FiguresRow>($"""
            {RoomHours}
            select h.room_id as RoomId, p.start, count(distinct h.hour::date)::int as Days, min(h.min) as Min, avg(h.avg) as Average, max(h.max) as Max
            from unnest(@starts, @figureEnds) as p (start, until)
            join room_hours h on h.hour >= p.start and h.hour < p.until
            where h.room_id = any(@ids)
            group by h.room_id, p.start
            """, parameters)).ToDictionary(r => (r.RoomId, r.Start));
        var points = (await conn.QueryAsync<PointRow>($"""
            {RoomHours}
            select h.room_id as RoomId, p.start, h.hour::date - p.start + 1 as Day, avg(h.avg) as Average
            from unnest(@starts, @pointEnds) as p (start, until)
            join room_hours h on h.hour >= p.start and h.hour < p.until
            where h.room_id = any(@ids)
            group by h.room_id, p.start, day
            order by day
            """, parameters)).ToLookup(r => (r.RoomId, r.Start), r => new DayPoint(r.Day, r.Average));

        return new Comparison(firstDays, rooms.Select(room =>
        {
            var latest = figures.GetValueOrDefault((room.Id, starts[0]))?.Average;
            return new RoomComparison(room, periods.Select(p =>
            {
                var whole = figures.GetValueOrDefault((room.Id, p.Start));
                return new PeriodFigures(
                    p.Start.ToString(MonthFormat, CultureInfo.InvariantCulture), p.Days, whole?.Days ?? 0, whole?.Average, whole?.Min, whole?.Max,
                    whole?.Average - latest, p.Length, p.Completed, points[(room.Id, p.Start)].ToList());
            }).ToList());
        }).ToList());
    }

    // The day under way in the home.
    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timezone.Zone).DateTime);

    private static Task<bool> MetricExistsAsync(NpgsqlConnection conn, string metric) =>
        conn.ExecuteScalarAsync<bool>("select exists (select 1 from metrics where key = @metric)", new { metric });

    private sealed record FiguresRow(Guid RoomId, DateOnly Start, int Days, double Min, double Average, double Max);

    private sealed record PointRow(Guid RoomId, DateOnly Start, int Day, double Average);
}
