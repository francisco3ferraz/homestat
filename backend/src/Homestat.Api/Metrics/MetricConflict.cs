using Homestat.Api.Contract;

namespace Homestat.Api.Metrics;

/// <summary>A Device announcing a known Metric with a different unit or kind than the Metric's. Its Readings for the Metric are held.</summary>
/// <param name="Unit">The unit the Device announces; null for a boolean.</param>
/// <param name="Kind">The kind the Device announces.</param>
public sealed record MetricConflict(string DeviceId, string Metric, string? Unit, MetricKind Kind, DateTimeOffset RaisedAt);
