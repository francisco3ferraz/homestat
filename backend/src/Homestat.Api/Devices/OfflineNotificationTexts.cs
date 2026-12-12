using Homestat.Api.Notifications;

namespace Homestat.Api.Devices;

/// <summary>The WhatsApp text of each Notification to the Admins about an Offline Device.</summary>
public static class OfflineNotificationTexts
{
    /// <param name="Device">The Device's name.</param>
    /// <param name="Room">The Device's Room; null for an Unassigned Device.</param>
    public sealed record Subject(string Device, string? Room);

    public static string Offline(Subject s, TimeSpan offline) =>
        $"Homestat: {Describe(s)} has been offline for {Durations.Describe(offline)}.";

    public static string BackOnline(Subject s, TimeSpan offline) =>
        $"Homestat: {Describe(s)} is back online after {Durations.Describe(offline)} offline.";

    private static string Describe(Subject s) => s.Room is null ? $"the Unassigned Device {s.Device}" : $"{s.Device} in {s.Room}";
}
