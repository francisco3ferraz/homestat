namespace Homestat.RuleEngine;

public abstract record Condition
{
    /// <returns>Null when the value is of the other kind, so it can neither meet nor clear the condition.</returns>
    internal abstract bool? Holds(object value);

    public abstract record Numeric : Condition
    {
        internal sealed override bool? Holds(object value) => value is double number ? Holds(number) : null;

        private protected abstract bool Holds(double value);
    }

    public abstract record Boolean : Condition
    {
        internal sealed override bool? Holds(object value) => value is bool state ? Holds(state) : null;

        private protected abstract bool Holds(bool value);
    }

    public sealed record GreaterThan(double Threshold) : Numeric
    {
        private protected override bool Holds(double value) => value > Threshold;
    }

    public sealed record AtLeast(double Threshold) : Numeric
    {
        private protected override bool Holds(double value) => value >= Threshold;
    }

    public sealed record LessThan(double Threshold) : Numeric
    {
        private protected override bool Holds(double value) => value < Threshold;
    }

    public sealed record AtMost(double Threshold) : Numeric
    {
        private protected override bool Holds(double value) => value <= Threshold;
    }

    /// <summary>Holds below <paramref name="Min"/> or above <paramref name="Max"/>; both bounds count as inside.</summary>
    public sealed record Outside(double Min, double Max) : Numeric
    {
        private protected override bool Holds(double value) => value < Min || value > Max;
    }

    public sealed record IsYes : Boolean
    {
        private protected override bool Holds(bool value) => value;
    }

    public sealed record IsNo : Boolean
    {
        private protected override bool Holds(bool value) => !value;
    }
}
