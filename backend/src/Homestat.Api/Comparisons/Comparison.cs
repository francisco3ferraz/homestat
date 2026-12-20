using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>One Metric in one or more Rooms over two to five Periods.</summary>
/// <param name="FirstDays">
/// How many days the latest Period has completed while it is unfinished: every Period's figures then cover only that many of its first days.
/// Null when every Period is finished.
/// </param>
/// <param name="Rooms">Each chosen Room, by name.</param>
public sealed record Comparison(int? FirstDays, IReadOnlyList<RoomComparison> Rooms);

/// <param name="Periods">Each chosen Period, latest first, those without Readings in the Room included.</param>
public sealed record RoomComparison(Room Room, IReadOnlyList<PeriodFigures> Periods);

/// <summary>One Metric in one Room over one Period. The figures are null when the days they cover have no Readings.</summary>
/// <param name="Period">The month, such as 2026-12.</param>
/// <param name="Days">How many days the figures cover.</param>
/// <param name="DaysWithReadings">How many of them have Readings.</param>
/// <param name="Average">The mean of their Hourly Summaries' averages, each hour counting equally.</param>
/// <param name="Difference">Its average minus that of the latest Period in the Comparison; null when either has no Readings.</param>
/// <param name="Length">How many days the whole Period has.</param>
/// <param name="Completed">How many of those are over.</param>
/// <param name="Points">One point per completed day with Readings, in order, those the figures don't cover included.</param>
public sealed record PeriodFigures(
    string Period, int Days, int DaysWithReadings, double? Average, double? Min, double? Max, double? Difference,
    int Length, int Completed, IReadOnlyList<DayPoint> Points);

/// <param name="Day">The day's number from the start of its Period, the first being 1.</param>
/// <param name="Average">The mean of the day's Hourly Summaries' averages, each hour counting equally.</param>
public sealed record DayPoint(int Day, double Average);
