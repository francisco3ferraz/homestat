using static Homestat.RuleEngine.Tests.Scenario;

namespace Homestat.RuleEngine.Tests;

public sealed class ConditionTests
{
    public static TheoryData<Condition, object, bool> Cases => new()
    {
        { new Condition.GreaterThan(30), 30.5, true },
        { new Condition.GreaterThan(30), 30.0, false },
        { new Condition.GreaterThan(30), 12.0, false },
        { new Condition.AtLeast(30), 30.0, true },
        { new Condition.AtLeast(30), 29.9, false },
        { new Condition.LessThan(5), 4.9, true },
        { new Condition.LessThan(5), 5.0, false },
        { new Condition.AtMost(5), 5.0, true },
        { new Condition.AtMost(5), 5.1, false },
        { new Condition.Outside(18, 24), 17.9, true },
        { new Condition.Outside(18, 24), 24.1, true },
        { new Condition.Outside(18, 24), 18.0, false },
        { new Condition.Outside(18, 24), 24.0, false },
        { new Condition.Outside(18, 24), 21.0, false },
        { new Condition.IsYes(), true, true },
        { new Condition.IsYes(), false, false },
        { new Condition.IsNo(), false, true },
        { new Condition.IsNo(), true, false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_reading_fires_a_rule_with_no_sustain_exactly_when_it_meets_the_condition(Condition condition, object value, bool fires)
    {
        var scenario = new Scenario(Rule.OnDevice(condition));

        var timeline = scenario.Timeline(Reading(0, value));

        Assert.Equal(fires ? ["Fired@0"] : [], timeline);
        Assert.Equal(fires ? [AlertPhase.Firing] : [], scenario.Alerts.Select(a => a.Phase));
    }

    [Fact]
    public void A_reading_of_the_wrong_kind_neither_fires_nor_clears_the_condition()
    {
        var scenario = new Scenario(Rule.OnDevice(new Condition.IsYes()));

        var timeline = scenario.Timeline(Reading(0, 1.0), Reading(10, true), Reading(20, 0.0), Reading(100, 0.0));

        Assert.Equal(["Fired@10"], timeline);
    }
}
