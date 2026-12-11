namespace Homestat.RuleEngine.Tests;

/// <summary>Feeds inputs through the engine one at a time, carrying the Alerts from each evaluation to the next.</summary>
public sealed class Scenario(params AlertRule[] rules)
{
    public static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public IReadOnlyList<AlertRule> Rules { get; set; } = rules;
    public IReadOnlyList<Alert> Alerts { get; private set; } = [];

    public static DateTimeOffset At(int seconds) => T0.AddSeconds(seconds);

    public static Input Reading(int seconds, object value, string deviceId = Rule.Device, string metric = Rule.Metric) =>
        new Input.Reading(deviceId, metric, value, At(seconds));

    public static Input Tick(int seconds) => new Input.Tick(At(seconds));

    public IReadOnlyList<Transition> Run(params Input[] inputs)
    {
        var transitions = new List<Transition>();
        foreach (var input in inputs)
        {
            var evaluation = Engine.Evaluate(Rules, Alerts, input);
            Alerts = evaluation.Alerts;
            transitions.AddRange(evaluation.Transitions);
        }
        return transitions;
    }

    /// <summary>The transitions as "Kind@seconds", for comparing against a literal list.</summary>
    public IReadOnlyList<string> Timeline(params Input[] inputs) =>
        Run(inputs).Select(t => $"{t.Kind}@{(t.Time - T0).TotalSeconds}").ToList();
}

public static class Rule
{
    public const string Device = "kitchen-1";
    public const string Metric = "temperature";

    public static DeviceRule OnDevice(Condition condition, int sustainSeconds = 0, int? reminderSeconds = null, string deviceId = Device, string metric = Metric) => new()
    {
        ReminderInterval = reminderSeconds is { } reminder ? TimeSpan.FromSeconds(reminder) : null,
        Id = Guid.NewGuid(),
        Metric = metric,
        Condition = condition,
        DeviceId = deviceId,
        Sustain = TimeSpan.FromSeconds(sustainSeconds),
    };

    public static RoomRule Covering(Condition condition, IEnumerable<string> deviceIds, string metric = Metric) => new()
    {
        Id = Guid.NewGuid(),
        Metric = metric,
        Condition = condition,
        DeviceIds = deviceIds.ToHashSet(),
    };
}
