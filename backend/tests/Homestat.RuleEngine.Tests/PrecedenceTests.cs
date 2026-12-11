using static Homestat.RuleEngine.Tests.Scenario;

namespace Homestat.RuleEngine.Tests;

public sealed class PrecedenceTests
{
    private const string Kitchen1 = "kitchen-1";
    private const string Kitchen2 = "kitchen-2";
    private static readonly Condition Hot = new Condition.GreaterThan(30);
    private static readonly Condition VeryHot = new Condition.GreaterThan(40);

    private static IReadOnlyList<Guid> FiredRules(AlertRule[] rules, Input reading) =>
        new Scenario(rules).Run(reading).Where(t => t.Kind == TransitionKind.Fired).Select(t => t.Alert.RuleId).ToList();

    [Fact]
    public void A_room_rule_fires_for_a_device_it_covers()
    {
        var room = Rule.Covering(Hot, [Kitchen1, Kitchen2]);

        Assert.Equal([room.Id], FiredRules([room], Reading(0, 35.0, Kitchen2)));
    }

    [Fact]
    public void A_room_rule_ignores_a_device_it_does_not_cover()
    {
        var room = Rule.Covering(Hot, [Kitchen1]);

        Assert.Empty(FiredRules([room], Reading(0, 35.0, Kitchen2)));
    }

    [Fact]
    public void Every_room_rule_covering_a_device_fires_its_own_alert()
    {
        var hot = Rule.Covering(Hot, [Kitchen1]);
        var veryHot = Rule.Covering(VeryHot, [Kitchen1, Kitchen2]);

        var fired = FiredRules([hot, veryHot], Reading(0, 45.0, Kitchen1));

        Assert.Equal(new HashSet<Guid> { hot.Id, veryHot.Id }, fired.ToHashSet());
    }

    [Fact]
    public void A_device_rule_replaces_every_room_rule_on_its_metric_for_its_device()
    {
        var hot = Rule.Covering(Hot, [Kitchen1]);
        var veryHot = Rule.Covering(VeryHot, [Kitchen1]);
        var greenhouse = Rule.OnDevice(new Condition.GreaterThan(50), deviceId: Kitchen1);

        Assert.Empty(FiredRules([hot, veryHot, greenhouse], Reading(0, 45.0, Kitchen1)));
        Assert.Equal([greenhouse.Id], FiredRules([hot, veryHot, greenhouse], Reading(0, 55.0, Kitchen1)));
    }

    [Fact]
    public void A_device_rule_leaves_room_rules_in_force_for_other_devices()
    {
        var room = Rule.Covering(Hot, [Kitchen1, Kitchen2]);
        var greenhouse = Rule.OnDevice(new Condition.GreaterThan(50), deviceId: Kitchen1);

        Assert.Equal([room.Id], FiredRules([room, greenhouse], Reading(0, 35.0, Kitchen2)));
    }

    [Fact]
    public void A_device_rule_leaves_room_rules_on_other_metrics_in_force()
    {
        var humid = Rule.Covering(new Condition.GreaterThan(70), [Kitchen1], metric: "humidity");
        var greenhouse = Rule.OnDevice(new Condition.GreaterThan(50), deviceId: Kitchen1);

        Assert.Equal([humid.Id], FiredRules([humid, greenhouse], Reading(0, 80.0, Kitchen1, "humidity")));
    }

    [Fact]
    public void A_disabled_device_rule_neither_fires_nor_replaces_room_rules()
    {
        var room = Rule.Covering(Hot, [Kitchen1]);
        var greenhouse = Rule.OnDevice(Hot, deviceId: Kitchen1) with { Enabled = false };

        Assert.Equal([room.Id], FiredRules([room, greenhouse], Reading(0, 35.0, Kitchen1)));
    }

    [Fact]
    public void A_disabled_room_rule_never_fires()
    {
        var room = Rule.Covering(Hot, [Kitchen1]) with { Enabled = false };

        Assert.Empty(FiredRules([room], Reading(0, 35.0, Kitchen1)));
    }
}
