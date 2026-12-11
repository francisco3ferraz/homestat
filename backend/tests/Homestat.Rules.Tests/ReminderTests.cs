using static Homestat.Rules.Tests.Scenario;

namespace Homestat.Rules.Tests;

public sealed class ReminderTests
{
    private static readonly Condition Hot = new Condition.GreaterThan(30);

    public static TheoryData<string, int, int?, Input[], string[]> Cases => new()
    {
        {
            "a rule with no reminder interval never reminds",
            0,
            null,
            [Reading(0, 31.0), Tick(600), Tick(100_000)],
            ["Fired@0"]
        },
        {
            "a reminder interval of zero never reminds",
            0,
            0,
            [Reading(0, 31.0), Tick(1), Tick(600)],
            ["Fired@0"]
        },
        {
            "a firing alert reminds once per interval",
            0,
            600,
            [Reading(0, 31.0), Tick(599), Tick(600), Tick(900), Tick(1199), Tick(1200)],
            ["Fired@0", "Reminder@600", "Reminder@1200"]
        },
        {
            "a reading reminds when one is due, as a tick does",
            0,
            600,
            [Reading(0, 31.0), Reading(600, 32.0)],
            ["Fired@0", "Reminder@600"]
        },
        {
            "a long silence sends one reminder, not every one missed",
            0,
            600,
            [Reading(0, 31.0), Tick(2000), Tick(2599), Tick(2600)],
            ["Fired@0", "Reminder@2000", "Reminder@2600"]
        },
        {
            "the interval counts from when the alert fired, not from when it was pending",
            120,
            600,
            [Reading(0, 31.0), Reading(120, 31.0), Tick(600), Tick(720)],
            ["Pending@0", "Fired@120", "Reminder@720"]
        },
        {
            "a pending alert never reminds",
            120,
            60,
            [Reading(0, 31.0), Tick(60), Tick(100)],
            ["Pending@0"]
        },
        {
            "a resolved alert stops reminding",
            0,
            600,
            [Reading(0, 31.0), Reading(10, 25.0), Reading(70, 25.0), Tick(600)],
            ["Fired@0", "Resolved@70"]
        },
        {
            "an alert that resolves when a reminder is due resolves without reminding",
            0,
            60,
            [Reading(0, 31.0), Reading(30, 25.0), Reading(90, 25.0)],
            ["Fired@0", "Resolved@90"]
        },
    };

    [Theory]
    [MemberData(nameof(Cases))]
#pragma warning disable xUnit1026 // The description names the case in the test explorer.
    public void A_firing_alert_reminds_on_the_rules_interval(string description, int sustainSeconds, int? reminderSeconds, Input[] inputs, string[] expected)
#pragma warning restore xUnit1026
    {
        var scenario = new Scenario(Rule.OnDevice(Hot, sustainSeconds, reminderSeconds));

        Assert.Equal(expected, scenario.Timeline(inputs));
    }
}
