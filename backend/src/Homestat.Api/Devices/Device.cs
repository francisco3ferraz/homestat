using Homestat.Api.Contract;

namespace Homestat.Api.Devices;

public sealed record Device(string Id, string? Name, Guid? RoomId, bool Online, DateTimeOffset? LastSeenAt, string? Firmware, IReadOnlyList<Sensor> Sensors);

public sealed record Sensor(string Key, IReadOnlyList<SensorMetric> Metrics);

public sealed record SensorMetric(string Key, string Name, string? Unit, MetricKind Kind, int IntervalSeconds);
