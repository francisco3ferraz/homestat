using Homestat.Api.Contract;

namespace Homestat.Api.Metrics;

/// <param name="Name">The display name: the Admin's override, or else <paramref name="DefaultName"/>.</param>
/// <param name="DefaultName">The name the first Device to announce the Metric gave it.</param>
/// <param name="Unit">Null for a boolean Metric.</param>
public sealed record Metric(string Key, string Name, string DefaultName, string? Unit, MetricKind Kind);
