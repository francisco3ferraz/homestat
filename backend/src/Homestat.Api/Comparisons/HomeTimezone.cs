namespace Homestat.Api.Comparisons;

/// <summary>Where the home's days and months start, which a Comparison goes by.</summary>
public sealed record HomeTimezone(TimeZoneInfo Zone)
{
    // No default: a wrong midnight would give figures that look right.
    public static HomeTimezone Read(IConfiguration config)
    {
        if (config["Home:Timezone"] is not { Length: > 0 } name)
            throw new InvalidOperationException("Home:Timezone is not set: the IANA name of the home's timezone, such as Europe/Lisbon.");
        // Windows names are found too where the system can translate them, but the database only knows IANA ones.
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) || !zone.HasIanaId)
            throw new InvalidOperationException($"Home:Timezone is \"{name}\", which isn't a known IANA timezone name, such as Europe/Lisbon.");
        return new HomeTimezone(zone);
    }
}
