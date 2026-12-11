using static Homestat.Rules.Tests.Scenario;

namespace Homestat.Rules.Tests;

public sealed class ForceResolveTests
{
    private const string Kitchen1 = "kitchen-1";
    private const string Kitchen2 = "kitchen-2";
    private static readonly Condition Hot = new Condition.GreaterThan(30);

    private static readonly RoomRule Kitchen = Rule.InRooms(Hot, [Kitchen1, Kitchen2]);
    private static readonly RoomRule Other = Rule.InRooms(Hot, [Kitchen1, Kitchen2]);

    /// <summary>Kitchen fires on both Devices, Other fires on kitchen-1 and is Pending on kitchen-2.</summary>
    private static Scenario Firing()
    {
        var scenario = new Scenario(Kitchen, Other with { Sustain = TimeSpan.FromSeconds(600) });
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2), Reading(600, 35.0, Kitchen1));
        return scenario;
    }

    public static TheoryData<string, Input, string[]> Cases => new()
    {
        { "moving a device", new Input.DeviceMoved(Kitchen1, At(700)), ["kitchen:kitchen-1:DeviceMoved", "other:kitchen-1:DeviceMoved"] },
        { "forgetting a device", new Input.DeviceForgotten(Kitchen2, At(700)), ["kitchen:kitchen-2:DeviceForgotten", "other:kitchen-2:DeviceForgotten"] },
        { "editing a rule", new Input.RuleEdited(Kitchen.Id, At(700)), ["kitchen:kitchen-1:RuleEdited", "kitchen:kitchen-2:RuleEdited"] },
        { "deleting a rule", new Input.RuleDeleted(Other.Id, At(700)), ["other:kitchen-1:RuleDeleted", "other:kitchen-2:RuleDeleted"] },
        { "disabling a rule", new Input.RuleDisabled(Other.Id, At(700)), ["other:kitchen-1:RuleDisabled", "other:kitchen-2:RuleDisabled"] },
        { "moving another device", new Input.DeviceMoved("hall-1", At(700)), [] },
        { "editing another rule", new Input.RuleEdited(Guid.NewGuid(), At(700)), [] },
    };

    [Theory]
    [MemberData(nameof(Cases))]
#pragma warning disable xUnit1026 // The description names the case in the test explorer.
    public void A_change_force_resolves_the_alerts_it_affects_pending_or_firing(string description, Input change, string[] expected)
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
        var scenario = new Scenario(Kitchen);
        scenario.Run(Reading(0, 35.0, Kitchen1));

        var timeline = scenario.Timeline(new Input.DeviceMoved(Kitchen1, At(10)), Reading(20, 35.0, Kitchen1));

        Assert.Equal(["ForceResolved@10", "Fired@20"], timeline);
    }

    [Fact]
    public void A_new_device_rule_force_resolves_the_room_rule_alerts_it_replaces()
    {
        var scenario = new Scenario(Kitchen);
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2));
        var greenhouse = Rule.OnDevice(Hot, deviceId: Kitchen1);
        scenario.Rules = [Kitchen, greenhouse];

        var transitions = scenario.Run(Reading(10, 35.0, Kitchen1));

        Assert.Equal(["kitchen:kitchen-1:NoLongerApplies", "greenhouse:kitchen-1:Fired"], transitions.Select(t => Describe(t, greenhouse.Id)));
    }

    [Fact]
    public void Any_input_force_resolves_an_alert_whose_rule_no_longer_covers_its_device()
    {
        var scenario = new Scenario(Kitchen);
        scenario.Run(Reading(0, 35.0, Kitchen1), Reading(0, 35.0, Kitchen2));
        scenario.Rules = [Kitchen with { DeviceIds = new HashSet<string> { Kitchen2 } }];

        var transitions = scenario.Run(Tick(10));

        Assert.Equal(["kitchen:kitchen-1:NoLongerApplies"], transitions.Select(Describe));
    }

    private static string Describe(Transition transition) => Describe(transition, null);

    private static string Describe(Transition transition, Guid? greenhouse)
    {
        var rule = transition.Alert.RuleId == Kitchen.Id ? "kitchen"
            : transition.Alert.RuleId == Other.Id ? "other"
            : transition.Alert.RuleId == greenhouse ? "greenhouse"
            : "?";
        var what = transition.Kind == TransitionKind.ForceResolved ? transition.Reason.ToString() : transition.Kind.ToString();
        return $"{rule}:{transition.Alert.DeviceId}:{what}";
    }
}
