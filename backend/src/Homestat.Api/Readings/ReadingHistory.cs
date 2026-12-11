using System.Text.Json.Serialization;

namespace Homestat.Api.Readings;

/// <summary>The Readings of one Metric on one Device over a range, either raw or summed up by hour.</summary>
/// <param name="Readings">Each Reading, in order of the Device's clock, when <paramref name="Resolution"/> is raw; otherwise empty.</param>
/// <param name="Hours">One summary per hour that has Readings, when <paramref name="Resolution"/> is hourly; otherwise empty.</param>
public sealed record ReadingHistory(HistoryResolution Resolution, IReadOnlyList<Reading> Readings, IReadOnlyList<HourlySummary> Hours);

[JsonConverter(typeof(JsonStringEnumConverter<HistoryResolution>))]
public enum HistoryResolution
{
    [JsonStringEnumMemberName("raw")] Raw,
    [JsonStringEnumMemberName("hourly")] Hourly,
}

/// <summary>The Readings the backend received in one hour. A boolean Metric counts yes as 1 and no as 0, so its avg is the share of Readings that were yes.</summary>
/// <param name="Hour">The start of the hour, by the backend's clock.</param>
public sealed record HourlySummary(DateTimeOffset Hour, double Min, double Avg, double Max);
