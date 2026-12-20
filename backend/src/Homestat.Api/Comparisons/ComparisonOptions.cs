using Homestat.Api.Rooms;

namespace Homestat.Api.Comparisons;

/// <summary>What a Comparison of one Metric can be made of.</summary>
/// <param name="Rooms">The Rooms with Readings for the Metric, by name.</param>
public sealed record ComparisonOptions(IReadOnlyList<Room> Rooms);
