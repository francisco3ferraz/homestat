using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>What a Comparison of one Metric can be made of: the Periods of each kind with Readings in any of the Rooms, latest first, the one under way included.</summary>
/// <param name="Rooms">The Rooms with Readings for the Metric, by name.</param>
public sealed record ComparisonOptions(
    IReadOnlyList<Room> Rooms, IReadOnlyList<PeriodOption> Months, IReadOnlyList<PeriodOption> Seasons, IReadOnlyList<PeriodOption> Years);

/// <param name="Period">The month, Season or year, such as 2026-12, 2026-winter or 2026.</param>
/// <param name="HasCompletedDay">Whether any of its Readings are from before today, whose Readings never count in a figure.</param>
public sealed record PeriodOption(string Period, bool HasCompletedDay);
