namespace Homestat.Rules;

/// <param name="Alerts">Every Alert not yet resolved, after the input.</param>
/// <param name="Transitions">What the input changed, in order.</param>
public sealed record Evaluation(IReadOnlyList<Alert> Alerts, IReadOnlyList<Transition> Transitions);

/// <summary>Decides what Alerts do. It is pure: every input carries its own time, and nothing is read or written.</summary>
public static class RuleEngine
{
    /// <param name="rules">Every Alert Rule, disabled ones included; Room Rules list the Devices their Rooms hold.</param>
    /// <param name="alerts">The Alerts not yet resolved, as the last evaluation returned them.</param>
    public static Evaluation Evaluate(IReadOnlyCollection<AlertRule> rules, IReadOnlyCollection<Alert> alerts, Input input)
    {
        var evaluation = new Run(rules, alerts, input.Time);

        switch (input)
        {
            case Input.DeviceMoved moved:
                evaluation.ForceResolve(a => a.DeviceId == moved.DeviceId, ForceResolveReason.DeviceMoved);
                break;
            case Input.DeviceForgotten forgotten:
                evaluation.ForceResolve(a => a.DeviceId == forgotten.DeviceId, ForceResolveReason.DeviceForgotten);
                break;
            case Input.RuleEdited edited:
                evaluation.ForceResolve(a => a.RuleId == edited.RuleId, ForceResolveReason.RuleEdited);
                break;
            case Input.RuleDeleted deleted:
                evaluation.ForceResolve(a => a.RuleId == deleted.RuleId, ForceResolveReason.RuleDeleted);
                break;
            case Input.RuleDisabled disabled:
                evaluation.ForceResolve(a => a.RuleId == disabled.RuleId, ForceResolveReason.RuleDisabled);
                break;
        }

        evaluation.ForceResolve(a => !evaluation.Applies(a), ForceResolveReason.NoLongerApplies);

        if (input is Input.Reading reading)
        {
            evaluation.Apply(reading);
        }

        evaluation.Remind();

        return new Evaluation([.. evaluation.Alerts.Values], evaluation.Transitions);
    }

    private sealed class Run(IReadOnlyCollection<AlertRule> rules, IReadOnlyCollection<Alert> alerts, DateTimeOffset time)
    {
        private readonly Dictionary<Guid, AlertRule> rulesById = rules.ToDictionary(r => r.Id);

        public Dictionary<(Guid RuleId, string DeviceId), Alert> Alerts { get; } = alerts.ToDictionary(a => (a.RuleId, a.DeviceId));
        public List<Transition> Transitions { get; } = [];

        public void ForceResolve(Func<Alert, bool> affected, ForceResolveReason reason)
        {
            foreach (var alert in Alerts.Values.Where(affected).ToList())
            {
                Alerts.Remove((alert.RuleId, alert.DeviceId));
                Transitions.Add(new Transition(TransitionKind.ForceResolved, alert, time, Reason: reason));
            }
        }

        public bool Applies(Alert alert)
        {
            if (rulesById.GetValueOrDefault(alert.RuleId) is not { } rule)
            {
                return false;
            }
            return Applicable(alert.DeviceId, rule.Metric).Contains(rule);
        }

        public void Apply(Input.Reading reading)
        {
            foreach (var rule in Applicable(reading.DeviceId, reading.Metric))
            {
                var key = (rule.Id, reading.DeviceId);
                if (Next(rule, Alerts.GetValueOrDefault(key), reading) is { } next)
                {
                    Alerts[key] = next;
                }
                else
                {
                    Alerts.Remove(key);
                }
            }
        }

        public void Remind()
        {
            foreach (var alert in Alerts.Values.ToList())
            {
                if (alert.Phase == AlertPhase.Firing
                    && rulesById[alert.RuleId].ReminderInterval is { } interval
                    && time - (alert.RemindedAt ?? alert.Since) >= interval)
                {
                    var reminded = alert with { RemindedAt = time };
                    Alerts[(alert.RuleId, alert.DeviceId)] = reminded;
                    Transitions.Add(new Transition(TransitionKind.Reminder, reminded, time));
                }
            }
        }

        /// <summary>The enabled rules on a Device's Metric: its Device Rules if it has any, or else the Room Rules covering it.</summary>
        private IReadOnlyList<AlertRule> Applicable(string deviceId, string metric)
        {
            var enabled = rules.Where(r => r.Enabled && r.Metric == metric).ToList();
            var deviceRules = enabled.OfType<DeviceRule>().Where(r => r.DeviceId == deviceId).ToList<AlertRule>();
            return deviceRules.Count > 0 ? deviceRules : [.. enabled.OfType<RoomRule>().Where(r => r.DeviceIds.Contains(deviceId))];
        }

        /// <returns>The Alert after the Reading, or null when there is none.</returns>
        private Alert? Next(AlertRule rule, Alert? alert, Input.Reading reading)
        {
            if (rule.Condition.Holds(reading.Value) is not { } holds)
            {
                return alert;
            }

            Alert Emit(TransitionKind kind, Alert changed)
            {
                Transitions.Add(new Transition(kind, changed, time, reading.Value));
                return changed;
            }

            switch (alert, holds)
            {
                case (null, false):
                    return null;
                case (null, true) when rule.Sustain <= TimeSpan.Zero:
                    return Emit(TransitionKind.Fired, new Alert(rule.Id, reading.DeviceId, AlertPhase.Firing, time));
                case (null, true):
                    return Emit(TransitionKind.Pending, new Alert(rule.Id, reading.DeviceId, AlertPhase.Pending, time));
                case ({ Phase: AlertPhase.Pending }, true) when time - alert.Since >= rule.Sustain:
                    return Emit(TransitionKind.Fired, alert with { Phase = AlertPhase.Firing, Since = time });
                case ({ Phase: AlertPhase.Pending }, true):
                    return alert;
                case ({ Phase: AlertPhase.Pending }, false):
                    Emit(TransitionKind.Resolved, alert);
                    return null;
                case ({ Phase: AlertPhase.Firing }, true):
                    return alert with { ClearSince = null };
                case ({ Phase: AlertPhase.Firing, ClearSince: { } clearSince }, false) when time - clearSince >= rule.ResolveWindow:
                    Emit(TransitionKind.Resolved, alert);
                    return null;
                case ({ Phase: AlertPhase.Firing }, false):
                    return alert with { ClearSince = alert.ClearSince ?? time };
                default:
                    throw new InvalidOperationException($"Unexpected {alert.Phase} Alert.");
            }
        }
    }
}
