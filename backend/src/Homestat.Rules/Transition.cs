namespace Homestat.Rules;

public enum TransitionKind
{
    Pending,
    Fired,
    /// <summary>The condition stopped holding: at once for a Pending Alert, after the resolve window for a Firing one.</summary>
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

/// <param name="Alert">The Alert after the transition, or as it last was for a resolved one: its phase tells a Firing Alert from one that never fired.</param>
/// <param name="Value">The Reading behind the transition, or null when a tick or a change made it.</param>
/// <param name="Reason">Why a ForceResolved transition happened; null for every other kind.</param>
public sealed record Transition(TransitionKind Kind, Alert Alert, DateTimeOffset Time, object? Value = null, ForceResolveReason? Reason = null);
