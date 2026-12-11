namespace Homestat.RuleEngine;

public enum TransitionKind
{
    Pending,
    /// <summary>A Pending Alert stopped before it fired, so nobody heard about it and nobody hears it end.</summary>
    Cancelled,
    Fired,
    /// <summary>The condition has been false for the rule's resolve window.</summary>
    Resolved,
    Reminder,
    ForceResolved,
}

public enum ForceResolveReason
{
    DeviceMoved,
    DeviceForgotten,
    RuleEdited,
    RuleDeleted,
    RuleDisabled,
    /// <summary>The rule is gone, disabled, no longer covers the Device, or a Device Rule replaced it, with no input saying which.</summary>
    NoLongerApplies,
}

/// <param name="Alert">The Alert after the transition, or as it last was for one that ended.</param>
/// <param name="Value">The Reading behind the transition, or null when a tick or a change made it.</param>
/// <param name="Reason">Why a change ended the Alert: set on ForceResolved, and on Cancelled when a change rather than a Reading cancelled it.</param>
public sealed record Transition(TransitionKind Kind, Alert Alert, DateTimeOffset Time, object? Value = null, ForceResolveReason? Reason = null);
