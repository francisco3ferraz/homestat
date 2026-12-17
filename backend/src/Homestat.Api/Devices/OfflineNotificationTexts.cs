using Homestat.Api.Notifications;

namespace Homestat.Api.Devices;

/// <summary>The WhatsApp text of each Notification to the Admins about an Offline Device.</summary>
public static class OfflineNotificationTexts
{
    public static string Offline(NotifiedDevice device, TimeSpan offline) =>
        $"Homestat: {device.Describe()} has been offline for {Durations.Describe(offline)}.";

    public static string BackOnline(NotifiedDevice device, TimeSpan offline) =>
        $"Homestat: {device.Describe()} is back online after {Durations.Describe(offline)} offline.";
}
