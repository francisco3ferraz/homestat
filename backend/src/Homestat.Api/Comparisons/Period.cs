using System.Globalization;

namespace Homestat.Api.Comparisons;

public enum PeriodKind
{
    Month,
    Season,
    Year,
}

/// <summary>A calendar month, Season or year, written as "2026-12", "2026-winter" or "2026": a winter by the year it starts in.</summary>
/// <param name="Start">Its first day.</param>
public sealed record Period(PeriodKind Kind, DateOnly Start)
{
    // In order of the month they start in: March, June, September and December.
    private static readonly string[] Seasons = ["spring", "summer", "autumn", "winter"];

    /// <summary>The day after its last.</summary>
    public DateOnly End => Start.AddMonths(Kind switch { PeriodKind.Month => 1, PeriodKind.Season => 3, _ => 12 });

    public int Days => End.DayNumber - Start.DayNumber;

    /// <summary>How many points a chart of it has: its days, or a year's months.</summary>
    public int Length => Kind == PeriodKind.Year ? 12 : Days;

    public static Period Containing(PeriodKind kind, DateOnly day) => new(kind, kind switch
    {
        PeriodKind.Month => new DateOnly(day.Year, day.Month, 1),
        // December is 0 months into its winter, January 1 and February 2.
        PeriodKind.Season => new DateOnly(day.Year, day.Month, 1).AddMonths(-(day.Month % 3)),
        _ => new DateOnly(day.Year, 1, 1),
    });

    /// <returns>Null when the text isn't a Period.</returns>
    public static Period? Parse(string text)
    {
        if (ParseDate(text, "yyyy-MM") is { } month)
            return new Period(PeriodKind.Month, month);
        if (ParseDate(text, "yyyy") is { } year)
            return new Period(PeriodKind.Year, year);
        if (text.Split('-') is [var startYear, var name] && ParseDate(startYear, "yyyy") is { } january && Array.IndexOf(Seasons, name) is >= 0 and var season)
            return new Period(PeriodKind.Season, january.AddMonths(2 + 3 * season));
        return null;
    }

    /// <summary>How many of its days are over on <paramref name="today"/>, a day it has started by.</summary>
    public int DaysCompleted(DateOnly today) => Math.Min(Days, today.DayNumber - Start.DayNumber);

    /// <summary>How many of its points are over on <paramref name="today"/>: a year's month only once its last day is.</summary>
    public int PointsCompleted(DateOnly today) =>
        Kind != PeriodKind.Year ? DaysCompleted(today) : today >= End ? Length : today.Month - 1;

    /// <summary>The day after the last of its first <paramref name="points"/> points.</summary>
    public DateOnly EndOfPoints(int points) => Kind == PeriodKind.Year ? Start.AddMonths(points) : Start.AddDays(points);

    public override string ToString() => Kind switch
    {
        PeriodKind.Month => Start.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        PeriodKind.Season => $"{Start.Year:D4}-{Seasons[Start.Month / 3 - 1]}",
        _ => Start.ToString("yyyy", CultureInfo.InvariantCulture),
    };

    private static DateOnly? ParseDate(string text, string format) =>
        DateOnly.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
