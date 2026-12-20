using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>One Metric in one or more Rooms over two to five Periods of one kind.</summary>
/// <param name="FirstDays">
/// How many days the latest Period has completed while it is unfinished: every Period's figures then cover only that many of its first days.
/// Null when every Period is finished.
/// </param>
/// <param name="Rooms">Each chosen Room, by name.</param>
public sealed record Comparison(int? FirstDays, IReadOnlyList<RoomComparison> Rooms);

/// <param name="Periods">Each chosen Period, latest first, those without Readings in the Room included.</param>
public sealed record RoomComparison(Room Room, IReadOnlyList<PeriodFigures> Periods);

/// <summary>One Metric in one Room over one Period. The figures are null when the days they cover have no Readings.</summary>
/// <param name="Period">The month, Season or year, such as 2026-12, 2026-winter or 2026.</param>
/// <param name="Days">How many days the figures cover.</param>
/// <param name="DaysWithReadings">How many of them have Readings.</param>
/// <param name="Average">The mean of their Hourly Summaries' averages, each hour counting equally; for a yes/no Metric the share of yes, from 0 to 1.</param>
/// <param name="Min">Null for a yes/no Metric.</param>
/// <param name="Max">Null for a yes/no Metric.</param>
/// <param name="Difference">Its average minus that of the latest Period in the Comparison; null when either has no Readings.</param>
/// <param name="Length">How many days the whole month or Season has, or 12 for a year, whose points are months.</param>
/// <param name="Completed">How many of those are over.</param>
/// <param name="Points">One point per completed day, or month of a year, with Readings, in order, those the figures don't cover included.</param>
public sealed record PeriodFigures(
    string Period, int Days, int DaysWithReadings, double? Average, double? Min, double? Max, double? Difference,
    int Length, int Completed, IReadOnlyList<PeriodPoint> Points);

/// <param name="Position">The number of the day, or of a year's month, from the start of its Period, the first being 1.</param>
/// <param name="Average">The mean of its Hourly Summaries' averages, each hour counting equally; for a yes/no Metric the share of yes, from 0 to 1.</param>
public sealed record PeriodPoint(int Position, double Average);
