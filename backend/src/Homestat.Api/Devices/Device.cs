using Homestat.Api.Contract;

namespace Homestat.Api.Devices;

/// <param name="Outdated">Whether it reports running a Firmware Release other than the Current Release.</param>
public sealed record Device(
    string Id, string? Name, Guid? RoomId, bool Online, DateTimeOffset? LastSeenAt, string? Firmware, bool Outdated, IReadOnlyList<Sensor> Sensors);

public sealed record Sensor(string Key, IReadOnlyList<SensorMetric> Metrics);

public sealed record SensorMetric(string Key, string Name, string? Unit, MetricKind Kind, int IntervalSeconds);
