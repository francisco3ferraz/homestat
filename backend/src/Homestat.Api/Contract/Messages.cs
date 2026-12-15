using System.Text.Json;
using System.Text.Json.Serialization;

namespace Homestat.Api.Contract;

[JsonConverter(typeof(JsonStringEnumConverter<MetricKind>))]
public enum MetricKind
{
    [JsonStringEnumMemberName("numeric")] Numeric,
    [JsonStringEnumMemberName("boolean")] Boolean,
}

public sealed record AnnounceMessage(string? Name, string? Firmware, IReadOnlyList<AnnouncedSensor> Sensors);

public sealed record AnnouncedSensor(string Key, IReadOnlyList<AnnouncedMetric> Metrics);

public sealed record AnnouncedMetric(string Key, string Name, string? Unit, MetricKind Kind, int Interval);

public sealed record StatusMessage(string State)
{
    public bool Online => State == "online";
}

/// <param name="Ts">The Device clock, in Unix epoch milliseconds.</param>
/// <param name="Values">A number or true/false per Metric key.</param>
public sealed record ReadingsMessage(long Ts, IReadOnlyDictionary<string, JsonElement> Values);

public static class Messages
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static T Parse<T>(ReadOnlySpan<byte> payload) =>
        JsonSerializer.Deserialize<T>(payload, Options) ?? throw new JsonException("payload is null");
}
