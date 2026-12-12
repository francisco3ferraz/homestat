using System.Globalization;

namespace Homestat.Api.Alerts;

/// <summary>The WhatsApp text of each Notification about an Alert.</summary>
public static class AlertNotificationTexts
{
    /// <param name="Room">The Alert's Room.</param>
    /// <param name="Device">The Device's name.</param>
    /// <param name="Metric">The Metric's display name.</param>
    /// <param name="Unit">The Metric's unit; null for a yes/no Metric.</param>
    public sealed record Subject(string Room, string Device, string Metric, string? Unit, RuleCondition Condition);

    public static string Fired(Subject s, object value) =>
        $"Homestat alert in {s.Room}: {s.Metric} on {s.Device} is {Value(value, s.Unit)} (rule: {Rule(s)}).";

    /// <param name="value">The Reading that showed the condition no longer holds.</param>
    public static string Cleared(Subject s, object value) =>
        $"Homestat resolved in {s.Room}: {s.Metric} on {s.Device} is no longer {Condition(s.Condition, s.Unit)} (now {Value(value, s.Unit)}).";

    public static string ForceResolved(Subject s, ResolveReason reason) =>
        $"Homestat alert ended in {s.Room}: {s.Metric} on {s.Device} (rule: {Rule(s)}). {Why(reason)}";

    /// <param name="firing">How long the Alert has been Firing.</param>
    public static string Reminder(Subject s, TimeSpan firing) =>
        $"Homestat reminder in {s.Room}: {s.Metric} on {s.Device} is still {Condition(s.Condition, s.Unit)}, for {Duration(firing)} now.";

    private static string Why(ResolveReason reason) => reason switch
    {
        ResolveReason.DeviceMoved => "The Device is no longer in the Room.",
        ResolveReason.DeviceForgotten => "The Device was forgotten.",
        ResolveReason.RuleEdited => "Its rule was edited.",
        ResolveReason.RuleDeleted => "Its rule was deleted.",
        ResolveReason.RuleDisabled => "Its rule was disabled.",
        ResolveReason.NoLongerApplies => "Its rule no longer covers the Device.",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static string Rule(Subject s) => s.Condition.Operator switch
    {
        ConditionOperator.IsYes => "is yes",
        ConditionOperator.IsNo => "is no",
        _ => Condition(s.Condition, s.Unit),
    };

    // As it reads after "is", "is still" or "is no longer".
    private static string Condition(RuleCondition condition, string? unit) => condition.Operator switch
    {
        ConditionOperator.GreaterThan => $"above {Number(condition.Threshold!.Value, unit)}",
        ConditionOperator.AtLeast => $"at least {Number(condition.Threshold!.Value, unit)}",
        ConditionOperator.LessThan => $"below {Number(condition.Threshold!.Value, unit)}",
        ConditionOperator.AtMost => $"at most {Number(condition.Threshold!.Value, unit)}",
        ConditionOperator.Outside => $"outside {Number(condition.Min!.Value, null)}–{Number(condition.Max!.Value, unit)}",
        ConditionOperator.IsYes => "yes",
        ConditionOperator.IsNo => "no",
        _ => throw new ArgumentOutOfRangeException(nameof(condition)),
    };

    private static string Value(object value, string? unit) => value switch
    {
        bool yes => yes ? "yes" : "no",
        double number => Number(number, unit),
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };

    private static string Number(double value, string? unit) =>
        value.ToString("0.##", CultureInfo.InvariantCulture) + (unit is null ? "" : $" {unit}");

    private static string Duration(TimeSpan span)
    {
        var minutes = (int)Math.Max(1, Math.Round(span.TotalMinutes));
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }
}
