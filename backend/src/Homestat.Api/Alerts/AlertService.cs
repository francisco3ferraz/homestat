using Dapper;
using Homestat.Api.Live;
using Homestat.Api.Readings;
using Npgsql;
using Rules = Homestat.RuleEngine;

namespace Homestat.Api.Alerts;

/// <summary>
/// Feeds Readings, the passing of time, and changes to Devices and Alert Rules into the Rule Engine, and keeps the
/// Alerts it decides on. Rule changes go through here too, so no Reading is ever judged against a half-made change.
/// </summary>
public sealed class AlertService(NpgsqlDataSource db, AlertRuleStore rules, LiveEvents events, TimeProvider clock)
{
    private const string SelectAlerts = """
        select id, rule_id as RuleId, device_id as DeviceId, room_id as RoomId, metric, operator, threshold, min, max, status,
            numeric_value as NumericValue, boolean_value as BooleanValue, started_at as StartedAt, fired_at as FiredAt,
            resolved_at as ResolvedAt, resolve_reason as ResolveReason, clear_since as ClearSince, reminded_at as RemindedAt
        from alerts
        """;

    // Inputs are judged one at a time: each starts from the Alerts the one before it left.
    private readonly SemaphoreSlim _evaluating = new(1, 1);

    /// <param name="readings">Readings that aren't held by a Metric Conflict.</param>
    public Task RecordReadingsAsync(IEnumerable<Reading> readings)
    {
        // A Reading is timed by when the backend received it, the clock that ticks and changes run on too.
        var inputs = readings.Select(r => (Rules.Input)new Rules.Input.Reading(r.DeviceId, r.Metric, r.Value, r.ReceivedAt)).ToList();
        return inputs.Count == 0 ? Task.CompletedTask : OneAtATimeAsync(() => EvaluateAsync(inputs));
    }

    /// <summary>Sends reminders that are due.</summary>
    public Task TickAsync() => OneAtATimeAsync(() => EvaluateAsync([new Rules.Input.Tick(clock.GetUtcNow())]));

    /// <summary>Ends the Device's Alerts, after it moved to another Room or out of every Room.</summary>
    public Task DeviceMovedAsync(string deviceId) =>
        OneAtATimeAsync(() => EvaluateAsync([new Rules.Input.DeviceMoved(deviceId, clock.GetUtcNow())]));

    /// <summary>Ends a forgotten Device's Alerts and deletes its Device Rules, so it comes back fresh.</summary>
    public Task DeviceForgottenAsync(string deviceId) => OneAtATimeAsync(async () =>
    {
        await rules.DeleteForDeviceAsync(deviceId);
        await EvaluateAsync([new Rules.Input.DeviceForgotten(deviceId, clock.GetUtcNow())]);
    });

    /// <remarks>The rule must have passed <see cref="AlertRuleStore.ValidateAsync"/>.</remarks>
    public Task<AlertRule> CreateRuleAsync(AlertRuleRequest request) => OneAtATimeAsync(async () =>
    {
        var rule = await rules.CreateAsync(request);
        // A new Device Rule replaces the Room Rules on its Device's Metric, so their Alerts end now.
        await EvaluateAsync([new Rules.Input.Tick(clock.GetUtcNow())]);
        return rule;
    });

    /// <remarks>The rule must have passed <see cref="AlertRuleStore.ValidateAsync"/>.</remarks>
    /// <returns>The rule as edited, or null when there is no such rule.</returns>
    public Task<AlertRule?> EditRuleAsync(Guid id, AlertRuleRequest request) => OneAtATimeAsync(async () =>
    {
        if (await rules.UpdateAsync(id, request) is not { } rule)
            return null;
        await EvaluateAsync([new Rules.Input.RuleEdited(id, clock.GetUtcNow())]);
        return rule;
    });

    /// <returns>False when there is no such rule.</returns>
    public Task<bool> DeleteRuleAsync(Guid id) => OneAtATimeAsync(async () =>
    {
        if (!await rules.DeleteAsync(id))
            return false;
        await EvaluateAsync([new Rules.Input.RuleDeleted(id, clock.GetUtcNow())]);
        return true;
    });

    /// <returns>False when there is no such rule.</returns>
    public Task<bool> SetRuleEnabledAsync(Guid id, bool enabled) => OneAtATimeAsync(async () =>
    {
        if (!await rules.SetEnabledAsync(id, enabled))
            return false;
        var now = clock.GetUtcNow();
        // An enabled Device Rule replaces the Room Rules on its Device's Metric, so their Alerts end now.
        await EvaluateAsync([enabled ? new Rules.Input.Tick(now) : new Rules.Input.RuleDisabled(id, now)]);
        return true;
    });

    /// <summary>The Pending and Firing Alerts, and the latest Resolved ones, newest first.</summary>
    /// <param name="resolved">How many Resolved Alerts to list.</param>
    public async Task<IReadOnlyList<Alert>> ListAsync(int resolved)
    {
        await using var conn = await db.OpenConnectionAsync();
        var rows = await conn.QueryAsync<AlertRow>($"""
            {SelectAlerts}
            where status <> 'resolved'
                or id in (select id from alerts where status = 'resolved' order by resolved_at desc, id limit @resolved)
            order by started_at desc, id
            """, new { resolved });
        return rows.Select(r => r.ToAlert()).ToList();
    }

    private async Task EvaluateAsync(IReadOnlyList<Rules.Input> inputs)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var ruleSet = await rules.ListAsync();
        var rooms = (await conn.QueryAsync<(string Id, Guid? RoomId)>(
            "select id, room_id from devices where discovered_at is not null", transaction: tx)).ToDictionary(d => d.Id, d => d.RoomId);
        var engineRules = ruleSet.Select(r => ToEngine(r, rooms)).ToList();
        var rulesById = ruleSet.ToDictionary(r => r.Id);
        var open = (await conn.QueryAsync<AlertRow>($"{SelectAlerts} where status <> 'resolved'", transaction: tx))
            .ToDictionary(r => (r.RuleId, r.DeviceId));

        var announced = new List<(string Type, Alert Alert)>();
        IReadOnlyList<Rules.Alert> alerts = open.Values.Select(r => r.ToEngine()).ToList();
        foreach (var input in inputs)
        {
            var evaluation = Rules.Engine.Evaluate(engineRules, alerts, input);
            foreach (var transition in evaluation.Transitions)
            {
                var key = (transition.Alert.RuleId, transition.Alert.DeviceId);
                var row = open.GetValueOrDefault(key);
                switch (transition.Kind)
                {
                    case Rules.TransitionKind.Pending:
                    case Rules.TransitionKind.Fired when row is null:
                        var rule = rulesById[transition.Alert.RuleId];
                        var firing = transition.Kind == Rules.TransitionKind.Fired;
                        row = new AlertRow(
                            Guid.NewGuid(), rule.Id, transition.Alert.DeviceId, rooms.GetValueOrDefault(transition.Alert.DeviceId), rule.Metric,
                            AlertRuleStore.OperatorToDb(rule.Condition.Operator), rule.Condition.Threshold, rule.Condition.Min, rule.Condition.Max,
                            firing ? "firing" : "pending", transition.Value as double?, transition.Value as bool?,
                            transition.Time.UtcDateTime, firing ? transition.Time.UtcDateTime : null, null, null, null, null);
                        await conn.ExecuteAsync("""
                            insert into alerts (id, rule_id, device_id, room_id, metric, operator, threshold, min, max, status,
                                numeric_value, boolean_value, started_at, fired_at)
                            values (@Id, @RuleId, @DeviceId, @RoomId, @Metric, @Operator, @Threshold, @Min, @Max, @Status,
                                @NumericValue, @BooleanValue, @StartedAt, @FiredAt)
                            """, row, tx);
                        open[key] = row;
                        announced.Add((firing ? LiveEventTypes.AlertFired : LiveEventTypes.AlertPending, row.ToAlert()));
                        break;
                    case Rules.TransitionKind.Fired:
                        row = row! with
                        {
                            Status = "firing",
                            FiredAt = transition.Time.UtcDateTime,
                            NumericValue = transition.Value as double?,
                            BooleanValue = transition.Value as bool?,
                        };
                        await conn.ExecuteAsync("""
                            update alerts set status = @Status, fired_at = @FiredAt, numeric_value = @NumericValue, boolean_value = @BooleanValue
                            where id = @Id
                            """, row, tx);
                        open[key] = row;
                        announced.Add((LiveEventTypes.AlertFired, row.ToAlert()));
                        break;
                    case Rules.TransitionKind.Cancelled:
                        await conn.ExecuteAsync("delete from alerts where id = @Id", row!, tx);
                        open.Remove(key);
                        announced.Add((LiveEventTypes.AlertCancelled, row!.ToAlert()));
                        break;
                    case Rules.TransitionKind.Resolved:
                    case Rules.TransitionKind.ForceResolved:
                        row = row! with
                        {
                            Status = "resolved",
                            ResolvedAt = transition.Time.UtcDateTime,
                            ResolveReason = ReasonToDb(transition.Reason is { } reason ? FromEngine(reason) : ResolveReason.Cleared),
                            ClearSince = null,
                        };
                        await conn.ExecuteAsync("""
                            update alerts set status = @Status, resolved_at = @ResolvedAt, resolve_reason = @ResolveReason, clear_since = null
                            where id = @Id
                            """, row, tx);
                        open.Remove(key);
                        announced.Add((LiveEventTypes.AlertResolved, row.ToAlert()));
                        break;
                }
            }

            // A Firing Alert's resolve window and reminders change without a transition, but must carry over to the next input.
            var before = alerts.ToDictionary(a => (a.RuleId, a.DeviceId));
            foreach (var alert in evaluation.Alerts.Where(a => before.GetValueOrDefault((a.RuleId, a.DeviceId)) is { } was && was != a))
            {
                var row = open[(alert.RuleId, alert.DeviceId)] with
                {
                    ClearSince = alert.ClearSince?.UtcDateTime,
                    RemindedAt = alert.RemindedAt?.UtcDateTime,
                };
                await conn.ExecuteAsync("update alerts set clear_since = @ClearSince, reminded_at = @RemindedAt where id = @Id", row, tx);
                open[(alert.RuleId, alert.DeviceId)] = row;
            }
            alerts = evaluation.Alerts;
        }
        await tx.CommitAsync();

        foreach (var (type, alert) in announced)
            events.Publish(type, alert);
    }

    private async Task<T> OneAtATimeAsync<T>(Func<Task<T>> work)
    {
        await _evaluating.WaitAsync();
        try
        {
            return await work();
        }
        finally
        {
            _evaluating.Release();
        }
    }

    private Task OneAtATimeAsync(Func<Task> work) =>
        OneAtATimeAsync(async () =>
        {
            await work();
            return true;
        });

    private static Rules.AlertRule ToEngine(AlertRule rule, IReadOnlyDictionary<string, Guid?> rooms)
    {
        var condition = ToEngine(rule.Condition);
        var reminder = rule.ReminderSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
        var sustain = TimeSpan.FromSeconds(rule.SustainSeconds);
        if (rule.DeviceId is { } deviceId)
        {
            return new Rules.DeviceRule
            {
                Id = rule.Id,
                Metric = rule.Metric,
                Condition = condition,
                Enabled = rule.Enabled,
                Sustain = sustain,
                ReminderInterval = reminder,
                DeviceId = deviceId,
            };
        }
        // Unassigned Devices are in no Room, so no Room Rule covers them, not even one covering every Room.
        var covered = rooms.Where(d => d.Value is { } room && (rule.AllRooms || rule.RoomIds.Contains(room))).Select(d => d.Key).ToHashSet();
        return new Rules.RoomRule
        {
            Id = rule.Id,
            Metric = rule.Metric,
            Condition = condition,
            Enabled = rule.Enabled,
            Sustain = sustain,
            ReminderInterval = reminder,
            DeviceIds = covered,
        };
    }

    private static Rules.Condition ToEngine(RuleCondition condition) => condition.Operator switch
    {
        ConditionOperator.GreaterThan => new Rules.Condition.GreaterThan(condition.Threshold!.Value),
        ConditionOperator.AtLeast => new Rules.Condition.AtLeast(condition.Threshold!.Value),
        ConditionOperator.LessThan => new Rules.Condition.LessThan(condition.Threshold!.Value),
        ConditionOperator.AtMost => new Rules.Condition.AtMost(condition.Threshold!.Value),
        ConditionOperator.Outside => new Rules.Condition.Outside(condition.Min!.Value, condition.Max!.Value),
        ConditionOperator.IsYes => new Rules.Condition.IsYes(),
        ConditionOperator.IsNo => new Rules.Condition.IsNo(),
        _ => throw new ArgumentOutOfRangeException(nameof(condition)),
    };

    private static ResolveReason FromEngine(Rules.ForceResolveReason reason) => reason switch
    {
        Rules.ForceResolveReason.DeviceMoved => ResolveReason.DeviceMoved,
        Rules.ForceResolveReason.DeviceForgotten => ResolveReason.DeviceForgotten,
        Rules.ForceResolveReason.RuleEdited => ResolveReason.RuleEdited,
        Rules.ForceResolveReason.RuleDeleted => ResolveReason.RuleDeleted,
        Rules.ForceResolveReason.RuleDisabled => ResolveReason.RuleDisabled,
        Rules.ForceResolveReason.NoLongerApplies => ResolveReason.NoLongerApplies,
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static string ReasonToDb(ResolveReason reason) => reason switch
    {
        ResolveReason.Cleared => "cleared",
        ResolveReason.DeviceMoved => "device-moved",
        ResolveReason.DeviceForgotten => "device-forgotten",
        ResolveReason.RuleEdited => "rule-edited",
        ResolveReason.RuleDeleted => "rule-deleted",
        ResolveReason.RuleDisabled => "rule-disabled",
        ResolveReason.NoLongerApplies => "no-longer-applies",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static ResolveReason ReasonFromDb(string reason) => Enum.GetValues<ResolveReason>().Single(r => ReasonToDb(r) == reason);

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record AlertRow(
        Guid Id, Guid RuleId, string DeviceId, Guid? RoomId, string Metric, string Operator, double? Threshold, double? Min, double? Max,
        string Status, double? NumericValue, bool? BooleanValue, DateTime StartedAt, DateTime? FiredAt, DateTime? ResolvedAt,
        string? ResolveReason, DateTime? ClearSince, DateTime? RemindedAt)
    {
        public Alert ToAlert() => new(
            Id, RuleId, DeviceId, RoomId, Metric,
            new RuleCondition(AlertRuleStore.OperatorFromDb(Operator), Threshold, Min, Max),
            Enum.Parse<AlertStatus>(Status, ignoreCase: true),
            (object?)NumericValue ?? BooleanValue!.Value,
            AsUtc(StartedAt),
            FiredAt is { } fired ? AsUtc(fired) : null,
            ResolvedAt is { } resolved ? AsUtc(resolved) : null,
            ResolveReason is { } reason ? ReasonFromDb(reason) : null);

        public Rules.Alert ToEngine() => Status == "pending"
            ? new Rules.Alert(RuleId, DeviceId, Rules.AlertPhase.Pending, AsUtc(StartedAt))
            : new Rules.Alert(RuleId, DeviceId, Rules.AlertPhase.Firing, AsUtc(FiredAt!.Value),
                ClearSince is { } clear ? AsUtc(clear) : null, RemindedAt is { } reminded ? AsUtc(reminded) : null);
    }
}
