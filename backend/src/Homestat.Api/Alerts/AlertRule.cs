using System.Text.Json.Serialization;

namespace Homestat.Api.Alerts;

/// <summary>A condition on a Metric: a Device Rule when <paramref name="DeviceId"/> is set, otherwise a Room Rule.</summary>
/// <param name="DeviceId">The Device a Device Rule is pinned to; null for a Room Rule.</param>
/// <param name="AllRooms">Whether a Room Rule covers every Room, including Rooms made later.</param>
/// <param name="RoomIds">The Rooms a Room Rule covers when it doesn't cover them all.</param>
/// <param name="SustainSeconds">How long the condition must hold before the Alert fires. It must then stay false as long before the Alert resolves, but never less than 60 s, so a value hovering at the threshold doesn't flap.</param>
/// <param name="ReminderSeconds">How often a Firing Alert reminds; null never does.</param>
public sealed record AlertRule(
    Guid Id,
    string Metric,
    string? DeviceId,
    bool AllRooms,
    IReadOnlyList<Guid> RoomIds,
    RuleCondition Condition,
    int SustainSeconds,
    int? ReminderSeconds,
    bool Enabled);

/// <param name="Threshold">The value a greater-than, at-least, less-than or at-most condition compares against.</param>
/// <param name="Min">The lowest value inside the range of an outside condition.</param>
/// <param name="Max">The highest value inside the range of an outside condition.</param>
public sealed record RuleCondition(ConditionOperator Operator, double? Threshold = null, double? Min = null, double? Max = null);

[JsonConverter(typeof(JsonStringEnumConverter<ConditionOperator>))]
public enum ConditionOperator
{
    [JsonStringEnumMemberName("greater-than")] GreaterThan,
    [JsonStringEnumMemberName("at-least")] AtLeast,
    [JsonStringEnumMemberName("less-than")] LessThan,
    [JsonStringEnumMemberName("at-most")] AtMost,
    /// <summary>Below min or above max; both bounds count as inside.</summary>
    [JsonStringEnumMemberName("outside")] Outside,
    [JsonStringEnumMemberName("is-yes")] IsYes,
    [JsonStringEnumMemberName("is-no")] IsNo,
}

/// <summary>An Alert Rule as the Admin writes it. Give deviceId for a Device Rule, or allRooms or roomIds for a Room Rule.</summary>
public sealed record AlertRuleRequest(
    string? Metric,
    string? DeviceId,
    bool AllRooms,
    IReadOnlyList<Guid>? RoomIds,
    RuleCondition? Condition,
    int SustainSeconds,
    int? ReminderSeconds);
