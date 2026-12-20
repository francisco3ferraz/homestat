using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>What a Comparison of one Metric can be made of.</summary>
/// <param name="Rooms">The Rooms with Readings for the Metric, by name.</param>
/// <param name="Months">The finished months with Readings for the Metric in any of the Rooms, such as 2026-12, latest first.</param>
public sealed record ComparisonOptions(IReadOnlyList<Room> Rooms, IReadOnlyList<string> Months);
