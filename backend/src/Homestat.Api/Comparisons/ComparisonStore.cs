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
        var months = await conn.QueryAsync<string>($"""
            {RoomHours}
            select distinct to_char(hour, 'YYYY-MM') as month
            from room_hours
            where hour < @thisMonth
            order by month desc
            """, new { metric, timezone = timezone.Zone.Id, thisMonth = ThisMonth().ToDateTime(TimeOnly.MinValue) });
        return new ComparisonOptions(rooms.ToList(), months.ToList());
    }

    /// <summary>Reads a month such as "2026-12" into its first day. Null when it isn't one, or isn't over in the home yet.</summary>
    public DateOnly? FinishedMonth(string month) =>
        DateOnly.TryParseExact(month, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) && start < ThisMonth() ? start : null;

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

        // A row per day, and one with no day for the whole month: averaging the days would count an hour of a day with
        // few of them for more.
        var periods = months.OrderDescending().Select(m => (Name: m.ToString(MonthFormat, CultureInfo.InvariantCulture), Start: m)).ToList();
        var rows = (await conn.QueryAsync<FiguresRow>($"""
            {RoomHours}, month_hours as (
                select room_id, to_char(hour, 'YYYY-MM') as month, extract(day from hour)::int as day, min, avg, max
                from room_hours
                where room_id = any(@ids))
            select room_id as RoomId, month, day, count(distinct day)::int as Days, min(min) as Min, avg(avg) as Average, max(max) as Max
            from month_hours
            where month = any(@names)
            group by grouping sets ((room_id, month, day), (room_id, month))
            order by day
            """, new { metric, timezone = timezone.Zone.Id, ids, names = periods.Select(p => p.Name).ToArray() }))
            .ToLookup(r => (r.RoomId, r.Month));

        return new Comparison(rooms.Select(room =>
        {
            var latest = Whole(room, periods[0].Name)?.Average;
            return new RoomComparison(room, periods.Select(p =>
            {
                var whole = Whole(room, p.Name);
                return new PeriodFigures(
                    p.Name, DateTime.DaysInMonth(p.Start.Year, p.Start.Month), whole?.Days ?? 0, whole?.Average, whole?.Min, whole?.Max, whole?.Average - latest,
                    rows[(room.Id, p.Name)].Where(r => r.Day is not null).Select(r => new DayPoint(r.Day!.Value, r.Average)).ToList());
            }).ToList());
        }).ToList());

        FiguresRow? Whole(Room room, string month) => rows[(room.Id, month)].SingleOrDefault(r => r.Day is null);
    }

    // The first day of the month under way in the home.
    private DateOnly ThisMonth()
    {
        var now = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timezone.Zone);
        return new DateOnly(now.Year, now.Month, 1);
    }

    private static Task<bool> MetricExistsAsync(NpgsqlConnection conn, string metric) =>
        conn.ExecuteScalarAsync<bool>("select exists (select 1 from metrics where key = @metric)", new { metric });

    private sealed record FiguresRow(Guid RoomId, string Month, int? Day, int Days, double Min, double Average, double Max);
}
