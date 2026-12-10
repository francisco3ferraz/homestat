namespace Homestat.Api.Readings;

/// <param name="Value">A number for a numeric Metric, true or false for a boolean one.</param>
/// <param name="Time">When the Device took the Reading, by its own clock.</param>
/// <param name="ReceivedAt">When the backend received it.</param>
public sealed record Reading(string DeviceId, string Metric, object Value, DateTimeOffset Time, DateTimeOffset ReceivedAt);
