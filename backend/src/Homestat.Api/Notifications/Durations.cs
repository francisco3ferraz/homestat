namespace Homestat.Api.Notifications;

public static class Durations
{
    /// <summary>How long something lasted, to the minute, as a Notification's text says it.</summary>
    public static string Describe(TimeSpan span)
    {
        var minutes = (int)Math.Max(1, Math.Round(span.TotalMinutes));
        return minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }
}
