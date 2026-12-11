using System.Text.Json.Serialization;

namespace Homestat.Api.Alerts;

/// <summary>One occurrence of an Alert Rule's condition holding on one Device.</summary>
/// <param name="RoomId">The Device's Room when the Alert started; null for an Unassigned Device, whose Alerts notify nobody.</param>
/// <param name="Metric">The rule's Metric.</param>
/// <param name="Condition">The rule's condition when the Alert started.</param>
/// <param name="Value">The Reading that fired the Alert, or while Pending the one that started it: a number or true/false.</param>
/// <param name="StartedAt">When the condition started holding.</param>
/// <param name="FiredAt">When the condition had held for the rule's sustain duration.</param>
/// <param name="ResolveReason">Why a Resolved Alert ended.</param>
public sealed record Alert(
    Guid Id,
    Guid RuleId,
    string DeviceId,
    Guid? RoomId,
    string Metric,
    RuleCondition Condition,
    AlertStatus Status,
    object Value,
    DateTimeOffset StartedAt,
    DateTimeOffset? FiredAt,
    DateTimeOffset? ResolvedAt,
    ResolveReason? ResolveReason);

[JsonConverter(typeof(JsonStringEnumConverter<AlertStatus>))]
public enum AlertStatus
{
    /// <summary>The condition holds, but not yet for the rule's sustain duration.</summary>
    [JsonStringEnumMemberName("pending")] Pending,
    [JsonStringEnumMemberName("firing")] Firing,
    [JsonStringEnumMemberName("resolved")] Resolved,
}

[JsonConverter(typeof(JsonStringEnumConverter<ResolveReason>))]
public enum ResolveReason
{
    /// <summary>The condition stopped holding for the rule's resolve window.</summary>
    [JsonStringEnumMemberName("cleared")] Cleared,
    /// <summary>The Device moved to another Room or out of every Room, so the Alert's audience changed.</summary>
    [JsonStringEnumMemberName("device-moved")] DeviceMoved,
    [JsonStringEnumMemberName("device-forgotten")] DeviceForgotten,
    [JsonStringEnumMemberName("rule-edited")] RuleEdited,
    [JsonStringEnumMemberName("rule-deleted")] RuleDeleted,
    [JsonStringEnumMemberName("rule-disabled")] RuleDisabled,
    /// <summary>The rule stopped covering the Device: a Device Rule replaced it, or its Room left the rule.</summary>
    [JsonStringEnumMemberName("no-longer-applies")] NoLongerApplies,
}
