using static Homestat.Rules.Tests.Scenario;

namespace Homestat.Rules.Tests;

public sealed class LifecycleTests
{
    private static readonly Condition Hot = new Condition.GreaterThan(30);

    public static TheoryData<string, int, Input[], string[]> Cases => new()
    {
        {
            "a sustained condition is pending until it has held for the sustain duration",
            120,
            [Reading(0, 31.0), Reading(60, 32.0), Reading(119, 32.0), Reading(120, 31.0), Reading(180, 33.0)],
            ["Pending@0", "Fired@120"]
        },
        {
            "a pending alert whose condition stops holding is cancelled at once, before it fires",
            120,
            [Reading(0, 31.0), Reading(60, 25.0), Reading(180, 25.0)],
            ["Pending@0", "Cancelled@60"]
        },
        {
            "a value flapping around the threshold while pending restarts the sustain",
            120,
            [Reading(0, 31.0), Reading(60, 29.0), Reading(90, 31.0), Reading(180, 31.0), Reading(210, 31.0)],
            ["Pending@0", "Cancelled@60", "Pending@90", "Fired@210"]
        },
        {
            "with no sustain, a firing alert resolves once the condition has been false for 60 seconds",
            0,
            [Reading(0, 31.0), Reading(30, 25.0), Reading(89, 25.0), Reading(90, 25.0)],
            ["Fired@0", "Resolved@90"]
        },
        {
            "with a short sustain, a firing alert still needs 60 seconds false to resolve",
            10,
            [Reading(0, 31.0), Reading(10, 31.0), Reading(20, 25.0), Reading(79, 25.0), Reading(80, 25.0)],
            ["Pending@0", "Fired@10", "Resolved@80"]
        },
        {
            "with a long sustain, a firing alert needs the condition false for the whole sustain to resolve",
            300,
            [Reading(0, 31.0), Reading(300, 31.0), Reading(400, 25.0), Reading(699, 25.0), Reading(700, 25.0)],
            ["Pending@0", "Fired@300", "Resolved@700"]
        },
        {
            "a value flapping around the threshold while firing restarts the resolve window",
            0,
            [Reading(0, 31.0), Reading(30, 29.0), Reading(60, 31.0), Reading(70, 29.0), Reading(120, 29.0), Reading(130, 29.0)],
            ["Fired@0", "Resolved@130"]
        },
        {
            "a resolved alert fires again as a new alert when the condition returns",
            0,
            [Reading(0, 31.0), Reading(10, 25.0), Reading(70, 25.0), Reading(80, 31.0)],
            ["Fired@0", "Resolved@70", "Fired@80"]
        },
        {
            "ticks alone never fire a pending alert",
            120,
            [Reading(0, 31.0), Tick(60), Tick(500)],
            ["Pending@0"]
        },
        {
            "ticks alone never resolve a firing alert, so a Device going offline keeps it firing",
            0,
            [Reading(0, 31.0), Reading(30, 25.0), Tick(100), Tick(10_000)],
            ["Fired@0"]
        },
        {
            "a reading of another metric or another device changes nothing",
            0,
            [Reading(0, 31.0), Reading(10, 25.0, metric: "humidity"), Reading(20, 25.0, deviceId: "other"), Reading(100, 25.0, metric: "humidity")],
            ["Fired@0"]
        },
    };

    [Theory]
    [MemberData(nameof(Cases))]
#pragma warning disable xUnit1026 // The description names the case in the test explorer.
    public void An_alert_moves_through_its_lifecycle(string description, int sustainSeconds, Input[] inputs, string[] expected)
#pragma warning restore xUnit1026
    {
        var scenario = new Scenario(Rule.OnDevice(Hot, sustainSeconds));

        Assert.Equal(expected, scenario.Timeline(inputs));
    }

    [Fact]
    public void A_firing_alert_stays_in_the_alerts_until_it_resolves()
    {
        var scenario = new Scenario(Rule.OnDevice(Hot, sustainSeconds: 60));

        scenario.Run(Reading(0, 31.0));
        Assert.Equal(AlertPhase.Pending, Assert.Single(scenario.Alerts).Phase);
        scenario.Run(Reading(60, 31.0));
        Assert.Equal(AlertPhase.Firing, Assert.Single(scenario.Alerts).Phase);
        scenario.Run(Reading(70, 25.0));
        Assert.Equal(AlertPhase.Firing, Assert.Single(scenario.Alerts).Phase);
        scenario.Run(Reading(130, 25.0));
        Assert.Empty(scenario.Alerts);
    }

    [Fact]
    public void A_transition_carries_the_value_of_the_reading_behind_it()
    {
        var scenario = new Scenario(Rule.OnDevice(Hot, sustainSeconds: 60));

        var transitions = scenario.Run(Reading(0, 31.0), Reading(60, 34.5), Reading(70, 25.0), Reading(130, 24.0));

        Assert.Equal([31.0, 34.5, 24.0], transitions.Select(t => t.Value));
    }
}
