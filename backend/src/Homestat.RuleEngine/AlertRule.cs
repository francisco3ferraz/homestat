namespace Homestat.RuleEngine;

public abstract record AlertRule
{
    private static readonly TimeSpan MinimumResolveWindow = TimeSpan.FromSeconds(60);

    public required Guid Id { get; init; }
    public required string Metric { get; init; }
    public required Condition Condition { get; init; }
    public bool Enabled { get; init; } = true;

    /// <summary>How long the condition must hold before the Alert fires; zero fires on the first Reading that meets it.</summary>
    public TimeSpan Sustain { get; init; }

    /// <summary>How often a Firing Alert reminds; null, zero or negative never does.</summary>
    public TimeSpan? ReminderInterval { get; init; }

    /// <summary>How long the condition must stay false before a Firing Alert resolves, so a value hovering at the threshold doesn't flap.</summary>
    public TimeSpan ResolveWindow => Sustain > MinimumResolveWindow ? Sustain : MinimumResolveWindow;
}

public sealed record DeviceRule : AlertRule
{
    public required string DeviceId { get; init; }
}

public sealed record RoomRule : AlertRule
{
    /// <summary>The Devices placed in the rule's Rooms right now.</summary>
    public required IReadOnlySet<string> DeviceIds { get; init; }
}
