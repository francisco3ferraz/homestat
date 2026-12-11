namespace Homestat.Rules.Tests;

public sealed class ConditionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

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
        var rule = new DeviceRule { Id = Guid.NewGuid(), Metric = "m", Condition = condition, DeviceId = "d" };

        var evaluation = RuleEngine.Evaluate([rule], [], new Input.Reading("d", "m", value, T0));

        if (fires)
        {
            var transition = Assert.Single(evaluation.Transitions);
            Assert.Equal(TransitionKind.Fired, transition.Kind);
            Assert.Equal(AlertPhase.Firing, Assert.Single(evaluation.Alerts).Phase);
        }
        else
        {
            Assert.Empty(evaluation.Transitions);
            Assert.Empty(evaluation.Alerts);
        }
    }

    [Fact]
    public void A_reading_of_the_wrong_kind_for_the_condition_is_ignored()
    {
        var rule = new DeviceRule { Id = Guid.NewGuid(), Metric = "m", Condition = new Condition.IsYes(), DeviceId = "d" };

        var evaluation = RuleEngine.Evaluate([rule], [], new Input.Reading("d", "m", 1.0, T0));

        Assert.Empty(evaluation.Transitions);
    }
}
