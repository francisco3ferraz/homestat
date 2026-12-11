using Dapper;
using Npgsql;

namespace Homestat.Api.Alerts;

/// <summary>The Alert Rules the Admin has written.</summary>
public sealed class AlertRuleStore(NpgsqlDataSource db)
{
    private const string SelectRules = """
        select id, metric, device_id as DeviceId, all_rooms as AllRooms, operator, threshold, min, max,
            sustain_seconds as SustainSeconds, reminder_seconds as ReminderSeconds, enabled
        from alert_rules
        """;

    public Task<IReadOnlyList<AlertRule>> ListAsync() => QueryAsync(null);

    public async Task<AlertRule?> GetAsync(Guid id) => (await QueryAsync(id)).SingleOrDefault();

    /// <summary>Checks a rule against the Metrics, Devices and Rooms there are.</summary>
    /// <returns>The rule's problems, by request field; empty when it is valid.</returns>
    public async Task<Dictionary<string, string[]>> ValidateAsync(AlertRuleRequest rule)
    {
        var errors = new Dictionary<string, string[]>();
        await using var conn = await db.OpenConnectionAsync();

        var kind = string.IsNullOrWhiteSpace(rule.Metric)
            ? null
            : await conn.ExecuteScalarAsync<string?>("select kind from metrics where key = @Metric", rule);
        if (kind is null)
            errors["metric"] = [string.IsNullOrWhiteSpace(rule.Metric) ? "Choose a Metric." : "There is no such Metric."];

        if (rule.Condition is not { } condition)
            errors["condition"] = ["Give a condition."];
        else if (ConditionProblem(condition, kind) is { } problem)
            errors[problem.Field] = [problem.Message];

        if (rule.DeviceId is not null)
        {
            if (rule.AllRooms || rule.RoomIds is { Count: > 0 })
                errors["roomIds"] = ["A Device Rule covers its Device, not Rooms."];
            else if (!await conn.ExecuteScalarAsync<bool>("select exists (select 1 from devices where id = @DeviceId and discovered_at is not null)", rule))
                errors["deviceId"] = ["There is no such Device."];
        }
        else if (rule.AllRooms && rule.RoomIds is { Count: > 0 })
            errors["roomIds"] = ["Choose all Rooms or some Rooms, not both."];
        else if (!rule.AllRooms && rule.RoomIds is not { Count: > 0 })
            errors["roomIds"] = ["A Room Rule needs at least one Room, or all Rooms."];
        else if (rule.RoomIds is { Count: > 0 } roomIds
                 && await conn.ExecuteScalarAsync<int>("select count(*)::int from rooms where id = any(@ids)", new { ids = roomIds.Distinct().ToArray() }) != roomIds.Distinct().Count())
            errors["roomIds"] = ["There is no such Room."];

        if (rule.SustainSeconds < 0)
            errors["sustainSeconds"] = ["The sustain duration can't be negative."];
        if (rule.ReminderSeconds <= 0)
            errors["reminderSeconds"] = ["Give a reminder interval above zero, or none."];
        return errors;
    }

    /// <remarks>The rule must have passed <see cref="ValidateAsync"/>.</remarks>
    public async Task<AlertRule> CreateAsync(AlertRuleRequest rule)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<Guid>("""
            insert into alert_rules (metric, device_id, all_rooms, operator, threshold, min, max, sustain_seconds, reminder_seconds)
            values (@Metric, @DeviceId, @AllRooms, @Operator, @Threshold, @Min, @Max, @SustainSeconds, @ReminderSeconds)
            returning id
            """, Row(rule), tx);
        await SetRoomsAsync(conn, tx, id, rule);
        await tx.CommitAsync();
        return (await GetAsync(id))!;
    }

    /// <remarks>The rule must have passed <see cref="ValidateAsync"/>.</remarks>
    /// <returns>The rule as edited, or null when there is no such rule.</returns>
    public async Task<AlertRule?> UpdateAsync(Guid id, AlertRuleRequest rule)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var parameters = new DynamicParameters(Row(rule));
        parameters.Add("id", id);
        var updated = await conn.ExecuteAsync("""
            update alert_rules set metric = @Metric, device_id = @DeviceId, all_rooms = @AllRooms, operator = @Operator,
                threshold = @Threshold, min = @Min, max = @Max, sustain_seconds = @SustainSeconds, reminder_seconds = @ReminderSeconds
            where id = @id
            """, parameters, tx);
        if (updated == 0)
            return null;
        await conn.ExecuteAsync("delete from alert_rule_rooms where rule_id = @id", new { id }, tx);
        await SetRoomsAsync(conn, tx, id, rule);
        await tx.CommitAsync();
        return await GetAsync(id);
    }

    /// <returns>False when there is no such rule.</returns>
    public async Task<bool> DeleteAsync(Guid id)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.ExecuteAsync("delete from alert_rules where id = @id", new { id }) > 0;
    }

    /// <returns>The IDs of the Device Rules deleted.</returns>
    public async Task<IReadOnlyList<Guid>> DeleteForDeviceAsync(string deviceId)
    {
        await using var conn = await db.OpenConnectionAsync();
        return (await conn.QueryAsync<Guid>("delete from alert_rules where device_id = @deviceId returning id", new { deviceId })).ToList();
    }

    /// <summary>The Room Rules that list the Room among their Rooms.</summary>
    public async Task<IReadOnlyList<Guid>> CoveringRoomAsync(Guid roomId)
    {
        await using var conn = await db.OpenConnectionAsync();
        return (await conn.QueryAsync<Guid>("select rule_id from alert_rule_rooms where room_id = @roomId", new { roomId })).ToList();
    }

    /// <returns>Whether the rule was enabled or disabled already, or null when there is no such rule.</returns>
    public async Task<bool?> SetEnabledAsync(Guid id, bool enabled)
    {
        await using var conn = await db.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<bool?>("""
            with old as (select enabled from alert_rules where id = @id for update)
            update alert_rules r set enabled = @enabled from old where r.id = @id
            returning old.enabled <> @enabled
            """, new { id, enabled });
    }

    private static (string Field, string Message)? ConditionProblem(RuleCondition condition, string? kind)
    {
        var boolean = condition.Operator is ConditionOperator.IsYes or ConditionOperator.IsNo;
        if (kind == "numeric" && boolean)
            return ("condition", "A numeric Metric needs a numeric condition.");
        if (kind == "boolean" && !boolean)
            return ("condition", "A yes/no Metric needs is-yes or is-no.");
        return condition.Operator switch
        {
            ConditionOperator.Outside when condition.Min is null || condition.Max is null =>
                ("condition", "Give the lowest and highest values inside the range."),
            ConditionOperator.Outside when condition.Min > condition.Max =>
                ("condition", "The range must not end below where it starts."),
            ConditionOperator.GreaterThan or ConditionOperator.AtLeast or ConditionOperator.LessThan or ConditionOperator.AtMost
                when condition.Threshold is null => ("condition", "Give a threshold."),
            _ => null,
        };
    }

    private static async Task SetRoomsAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid id, AlertRuleRequest rule)
    {
        if (rule.DeviceId is null && !rule.AllRooms)
            await conn.ExecuteAsync("insert into alert_rule_rooms (rule_id, room_id) select @id, unnest(@rooms)",
                new { id, rooms = rule.RoomIds!.Distinct().ToArray() }, tx);
    }

    // Keeps only the values the condition's operator uses.
    private static object Row(AlertRuleRequest rule)
    {
        var condition = rule.Condition!;
        var compares = condition.Operator is ConditionOperator.GreaterThan or ConditionOperator.AtLeast or ConditionOperator.LessThan or ConditionOperator.AtMost;
        var outside = condition.Operator == ConditionOperator.Outside;
        return new
        {
            Metric = rule.Metric!.Trim(),
            rule.DeviceId,
            AllRooms = rule.DeviceId is null && rule.AllRooms,
            Operator = OperatorToDb(condition.Operator),
            Threshold = compares ? condition.Threshold : null,
            Min = outside ? condition.Min : null,
            Max = outside ? condition.Max : null,
            rule.SustainSeconds,
            rule.ReminderSeconds,
        };
    }

    /// <param name="id">Null for every rule.</param>
    private async Task<IReadOnlyList<AlertRule>> QueryAsync(Guid? id)
    {
        await using var conn = await db.OpenConnectionAsync();
        var rules = await conn.QueryAsync<RuleRow>($"{SelectRules} where @id::uuid is null or id = @id order by created_at, id", new { id });
        var rooms = (await conn.QueryAsync<(Guid RuleId, Guid RoomId)>("""
            select rr.rule_id, rr.room_id from alert_rule_rooms rr join rooms r on r.id = rr.room_id
            where @id::uuid is null or rr.rule_id = @id
            order by lower(r.name), r.id
            """, new { id })).ToLookup(r => r.RuleId, r => r.RoomId);
        return rules.Select(r => new AlertRule(
            r.Id, r.Metric, r.DeviceId, r.AllRooms, rooms[r.Id].ToList(),
            new RuleCondition(OperatorFromDb(r.Operator), r.Threshold, r.Min, r.Max),
            r.SustainSeconds, r.ReminderSeconds, r.Enabled)).ToList();
    }

    internal static string OperatorToDb(ConditionOperator op) => op switch
    {
        ConditionOperator.GreaterThan => "greater-than",
        ConditionOperator.AtLeast => "at-least",
        ConditionOperator.LessThan => "less-than",
        ConditionOperator.AtMost => "at-most",
        ConditionOperator.Outside => "outside",
        ConditionOperator.IsYes => "is-yes",
        ConditionOperator.IsNo => "is-no",
        _ => throw new ArgumentOutOfRangeException(nameof(op)),
    };

    internal static ConditionOperator OperatorFromDb(string op) => Enum.GetValues<ConditionOperator>().Single(o => OperatorToDb(o) == op);

    private sealed record RuleRow(
        Guid Id, string Metric, string? DeviceId, bool AllRooms, string Operator, double? Threshold, double? Min, double? Max,
        int SustainSeconds, int? ReminderSeconds, bool Enabled);
}
