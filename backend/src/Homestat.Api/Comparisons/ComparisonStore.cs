using Dapper;
using Homestat.Api.Rooms;
using Npgsql;

namespace Homestat.Api.Comparisons;

public sealed class ComparisonStore(NpgsqlDataSource db, HomeTimezone timezone, TimeProvider clock)
{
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
        if (await MetricKindAsync(conn, metric) is null)
            return null;
        var rooms = await conn.QueryAsync<Room>($"""
            {RoomHours}
            select r.id, r.name
            from rooms r
            where exists (select 1 from room_hours h where h.room_id = r.id)
            order by lower(r.name), r.id
            """, new { metric, timezone = timezone.Zone.Id });
        var months = (await conn.QueryAsync<MonthRow>($"""
            {RoomHours}
            select date_trunc('month', hour)::date as Start, bool_or(hour < @today) as HasReadingsBeforeToday
            from room_hours
            group by 1
            order by 1 desc
            """, new { metric, timezone = timezone.Zone.Id, today = Today().ToDateTime(TimeOnly.MinValue) })).ToList();
        return new ComparisonOptions(rooms.ToList(), Offered(PeriodKind.Month), Offered(PeriodKind.Season), Offered(PeriodKind.Year));

        // Seasons and years are made of whole months, and grouping keeps the order the months come in.
        List<PeriodOption> Offered(PeriodKind kind) =>
            months.GroupBy(m => Period.Containing(kind, m.Start)).Select(p => new PeriodOption(p.Key.ToString(), p.Any(m => m.HasReadingsBeforeToday))).ToList();
    }

    /// <summary>Reads a Period such as "2026-12". Null when it isn't one, or hasn't started in the home yet.</summary>
    public Period? StartedPeriod(string text) => Period.Parse(text) is { } period && period.Start <= Today() ? period : null;

    /// <param name="chosen">The Periods to compare, all of one kind and started.</param>
    /// <returns>Null when there is no such Metric, or no such Room for one of the IDs.</returns>
    public async Task<Comparison?> CompareAsync(string metric, IReadOnlyList<Guid> roomIds, IReadOnlyList<Period> chosen)
    {
        await using var conn = await db.OpenConnectionAsync();
        if (await MetricKindAsync(conn, metric) is not { } kind)
            return null;
        var ids = roomIds.Distinct().ToArray();
        var rooms = (await conn.QueryAsync<Room>("select id, name from rooms where id = any(@ids) order by lower(name), id", new { ids })).ToList();
        if (rooms.Count != ids.Length)
            return null;

        var today = Today();
        var periods = chosen.OrderByDescending(p => p.Start).ToList();
        // Only the latest can be unfinished.
        int? firstDays = periods[0].End > today ? periods[0].DaysCompleted(today) : null;
        int DaysCovered(Period p) => Math.Min(p.Days, firstDays ?? p.Days);
        var parameters = new
        {
            metric,
            timezone = timezone.Zone.Id,
            ids,
            byMonth = periods[0].Kind == PeriodKind.Year,
            starts = periods.Select(p => p.Start).ToArray(),
            figureEnds = periods.Select(p => p.Start.AddDays(DaysCovered(p))).ToArray(),
            pointEnds = periods.Select(p => p.EndOfPoints(p.PointsCompleted(today))).ToArray(),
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
            select h.room_id as RoomId, p.start, case when @byMonth then extract(month from h.hour)::int else h.hour::date - p.start + 1 end as Position,
                avg(h.avg) as Average
            from unnest(@starts, @pointEnds) as p (start, until)
            join room_hours h on h.hour >= p.start and h.hour < p.until
            where h.room_id = any(@ids)
            group by 1, 2, 3
            order by 3
            """, parameters)).ToLookup(r => (r.RoomId, r.Start), r => new PeriodPoint(r.Position, r.Average));

        return new Comparison(firstDays, rooms.Select(room =>
        {
            var latest = figures.GetValueOrDefault((room.Id, periods[0].Start))?.Average;
            return new RoomComparison(room, periods.Select(p =>
            {
                var covered = figures.GetValueOrDefault((room.Id, p.Start));
                // Those of a yes/no Metric would only say whether it was ever no and ever yes.
                var extremes = kind == "numeric" ? covered : null;
                return new PeriodFigures(
                    p.ToString(), DaysCovered(p), covered?.Days ?? 0, covered?.Average, extremes?.Min, extremes?.Max, covered?.Average - latest,
                    p.Length, p.PointsCompleted(today), points[(room.Id, p.Start)].ToList());
            }).ToList());
        }).ToList());
    }

    // The day under way in the home.
    private DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timezone.Zone).DateTime);

    /// <returns>Null when there is no such Metric.</returns>
    private static Task<string?> MetricKindAsync(NpgsqlConnection conn, string metric) =>
        conn.ExecuteScalarAsync<string?>("select kind from metrics where key = @metric", new { metric });

    private sealed record MonthRow(DateOnly Start, bool HasReadingsBeforeToday);

    private sealed record FiguresRow(Guid RoomId, DateOnly Start, int Days, double Min, double Average, double Max);

    private sealed record PointRow(Guid RoomId, DateOnly Start, int Position, double Average);
}
