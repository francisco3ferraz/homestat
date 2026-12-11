namespace Homestat.RuleEngine;

public enum AlertPhase
{
    /// <summary>The condition holds, but not yet for the rule's sustain duration.</summary>
    Pending,
    Firing,
}

/// <summary>An Alert that has not resolved yet. There is at most one per rule and Device.</summary>
/// <param name="Since">When the condition started holding, while Pending; when the Alert fired, while Firing.</param>
/// <param name="ClearSince">While Firing, when the condition stopped holding, if it still doesn't.</param>
/// <param name="RemindedAt">While Firing, when the last reminder went out; null before the first.</param>
public sealed record Alert(Guid RuleId, string DeviceId, AlertPhase Phase, DateTimeOffset Since, DateTimeOffset? ClearSince = null, DateTimeOffset? RemindedAt = null);
