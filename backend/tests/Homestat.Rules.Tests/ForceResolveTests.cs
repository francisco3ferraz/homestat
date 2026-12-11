using static Homestat.Rules.Tests.Scenario;

namespace Homestat.Rules.Tests;

public sealed class ForceResolveTests
{
    private const string Kitchen1 = "kitchen-1";
    private const string Kitchen2 = "kitchen-2";
    private static readonly Condition Hot = new Condition.GreaterThan(30);

    private static readonly RoomRule Quick = Rule.Covering(Hot, [Kitchen1, Kitchen2]);
    private static readonly RoomRule Slow = Rule.Covering(Hot, [Kitchen1, Kitchen2]) with { Sustain = TimeSpan.FromSeconds(600) };
    private static readonly DeviceRule Greenhouse = Rule.OnDevice(Hot, deviceId: Kitchen1);

    /// <summary>Quick fires on both Devices; Slow fires on kitchen-1 and is still Pending on kitchen-2.</summary>
    private static Scenario Firing()
    {
        var scenario = new Scenario(Quick, Slow);
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2), Reading(600, 35.0, Kitchen1));
        return scenario;
    }

    public static TheoryData<string, Input, string[]> Cases => new()
    {
        { "moving a device", new Input.DeviceMoved(Kitchen1, At(700)), ["quick:kitchen-1:ForceResolved:DeviceMoved", "slow:kitchen-1:ForceResolved:DeviceMoved"] },
        { "forgetting a device", new Input.DeviceForgotten(Kitchen2, At(700)), ["quick:kitchen-2:ForceResolved:DeviceForgotten", "slow:kitchen-2:Cancelled:DeviceForgotten"] },
        { "editing a rule", new Input.RuleEdited(Quick.Id, At(700)), ["quick:kitchen-1:ForceResolved:RuleEdited", "quick:kitchen-2:ForceResolved:RuleEdited"] },
        { "deleting a rule", new Input.RuleDeleted(Slow.Id, At(700)), ["slow:kitchen-1:ForceResolved:RuleDeleted", "slow:kitchen-2:Cancelled:RuleDeleted"] },
        { "disabling a rule", new Input.RuleDisabled(Slow.Id, At(700)), ["slow:kitchen-1:ForceResolved:RuleDisabled", "slow:kitchen-2:Cancelled:RuleDisabled"] },
        { "moving another device", new Input.DeviceMoved("hall-1", At(700)), [] },
        { "editing another rule", new Input.RuleEdited(Guid.NewGuid(), At(700)), [] },
    };

    [Theory]
    [MemberData(nameof(Cases))]
#pragma warning disable xUnit1026 // The description names the case in the test explorer.
    public void A_change_force_resolves_the_firing_alerts_it_affects_and_cancels_the_pending_ones(string description, Input change, string[] expected)
#pragma warning restore xUnit1026
    {
        var scenario = Firing();
        var before = scenario.Alerts.Count;

        var transitions = scenario.Run(change);

        Assert.Equal(expected.Order(), transitions.Select(Describe).Order());
        Assert.All(transitions, t => Assert.Equal(At(700), t.Time));
        Assert.Equal(before - expected.Length, scenario.Alerts.Count);
    }

    [Fact]
    public void A_moved_device_whose_condition_still_holds_fires_a_new_alert()
    {
        var scenario = new Scenario(Quick);
        scenario.Run(Reading(0, 35.0, Kitchen1));

        var timeline = scenario.Timeline(new Input.DeviceMoved(Kitchen1, At(10)), Reading(20, 35.0, Kitchen1));

        Assert.Equal(["ForceResolved@10", "Fired@20"], timeline);
    }

    [Fact]
    public void A_new_device_rule_force_resolves_the_room_rule_alerts_it_replaces()
    {
        var scenario = new Scenario(Quick);
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2));
        scenario.Rules = [Quick, Greenhouse];

        var transitions = scenario.Run(Reading(10, 35.0, Kitchen1));

        Assert.Equal(["quick:kitchen-1:ForceResolved:NoLongerApplies", "greenhouse:kitchen-1:Fired"], transitions.Select(Describe));
    }

    [Fact]
    public void Any_input_force_resolves_an_alert_whose_rule_no_longer_covers_its_device()
    {
        var scenario = new Scenario(Quick);
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2));
        scenario.Rules = [Quick with { DeviceIds = new HashSet<string> { Kitchen2 } }];

        var transitions = scenario.Run(Tick(10));

        Assert.Equal(["quick:kitchen-1:ForceResolved:NoLongerApplies"], transitions.Select(Describe));
    }

    private static readonly Dictionary<Guid, string> RuleNames = new()
    {
        [Quick.Id] = "quick",
        [Slow.Id] = "slow",
        [Greenhouse.Id] = "greenhouse",
    };

    /// <summary>A transition as "rule:device:kind", followed by ":reason" when a change ended the Alert.</summary>
    private static string Describe(Transition transition) =>
        $"{RuleNames[transition.Alert.RuleId]}:{transition.Alert.DeviceId}:{transition.Kind}{(transition.Reason is { } reason ? $":{reason}" : "")}";
}
