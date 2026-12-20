using Homestat.Api.Devices;
using Homestat.Api.Notifications;

namespace Homestat.Api.Firmware;

/// <summary>The WhatsApp text of each Notification to the Admins that a Rollout failed.</summary>
public static class RolloutNotificationTexts
{
    public static string WentBack(string version, NotifiedDevice testDevice, string wentBackTo) =>
        $"Homestat: the Rollout of Firmware Release {version} failed: its Test Device, {testDevice.Describe()}, went back to {wentBackTo}.";

    public static string DidNotPass(string version, NotifiedDevice testDevice, TimeSpan failAfter) =>
        $"Homestat: the Rollout of Firmware Release {version} failed: it didn't pass within {Durations.Describe(failAfter)} on its Test Device, {testDevice.Describe()}.";
}
