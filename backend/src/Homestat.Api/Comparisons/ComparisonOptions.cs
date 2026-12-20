using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>What a Comparison of one Metric can be made of.</summary>
/// <param name="Rooms">The Rooms with Readings for the Metric, by name.</param>
/// <param name="Months">The months with Readings for the Metric in any of the Rooms, latest first, the one under way included.</param>
public sealed record ComparisonOptions(IReadOnlyList<Room> Rooms, IReadOnlyList<PeriodOption> Months);

/// <param name="Period">The month, such as 2026-12.</param>
/// <param name="HasCompletedDay">Whether any of its Readings are from before today, whose Readings never count in a figure.</param>
public sealed record PeriodOption(string Period, bool HasCompletedDay);
