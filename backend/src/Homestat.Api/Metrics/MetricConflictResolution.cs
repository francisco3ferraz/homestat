using System.Text.Json.Serialization;

namespace Homestat.Api.Metrics;

/// <summary>How the Admin settles a Metric Conflict.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MetricConflictResolution>))]
public enum MetricConflictResolution
{
    /// <summary>The Metric takes the Device's unit. Other Devices announcing the old one then conflict.</summary>
    [JsonStringEnumMemberName("adopt")] Adopt,

    /// <summary>The Metric keeps its unit, and the Device's unit is accepted as meaning the same, e.g. "C" for "°C".</summary>
    [JsonStringEnumMemberName("keep")] Keep,
}
