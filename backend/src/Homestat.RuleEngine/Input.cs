namespace Homestat.RuleEngine;

/// <param name="Time">The backend's clock, the same for every input, so sustain, resolve and reminder windows are measured on one clock.</param>
public abstract record Input(DateTimeOffset Time)
{
    /// <param name="Value">A number for a numeric Metric, true or false for a boolean one.</param>
    public sealed record Reading(string DeviceId, string Metric, object Value, DateTimeOffset Time) : Input(Time);

    /// <summary>The passing of time. It sends reminders but never fires or resolves an Alert: only Readings say whether a condition holds.</summary>
    public sealed record Tick(DateTimeOffset Time) : Input(Time);

    /// <summary>A change to a Device or a rule that force-resolves the Alerts it affects.</summary>
    public abstract record Change(DateTimeOffset Time) : Input(Time)
    {
        internal abstract ForceResolveReason Reason { get; }

        internal abstract bool Affects(Alert alert);
    }

    /// <summary>The Device moved to another Room, or out of every Room, so its Alerts' audience is no longer the one they fired for.</summary>
    public sealed record DeviceMoved(string DeviceId, DateTimeOffset Time) : Change(Time)
    {
        internal override ForceResolveReason Reason => ForceResolveReason.DeviceMoved;

        internal override bool Affects(Alert alert) => alert.DeviceId == DeviceId;
    }

    public sealed record DeviceForgotten(string DeviceId, DateTimeOffset Time) : Change(Time)
    {
        internal override ForceResolveReason Reason => ForceResolveReason.DeviceForgotten;

        internal override bool Affects(Alert alert) => alert.DeviceId == DeviceId;
    }

    public sealed record RuleEdited(Guid RuleId, DateTimeOffset Time) : Change(Time)
    {
        internal override ForceResolveReason Reason => ForceResolveReason.RuleEdited;

        internal override bool Affects(Alert alert) => alert.RuleId == RuleId;
    }

    public sealed record RuleDeleted(Guid RuleId, DateTimeOffset Time) : Change(Time)
    {
        internal override ForceResolveReason Reason => ForceResolveReason.RuleDeleted;

        internal override bool Affects(Alert alert) => alert.RuleId == RuleId;
    }

    public sealed record RuleDisabled(Guid RuleId, DateTimeOffset Time) : Change(Time)
    {
        internal override ForceResolveReason Reason => ForceResolveReason.RuleDisabled;

        internal override bool Affects(Alert alert) => alert.RuleId == RuleId;
    }
}
