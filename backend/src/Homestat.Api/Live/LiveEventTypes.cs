namespace Homestat.Api.Live;

public static class LiveEventTypes
{
    /// <summary>Tells the client it may have missed events that can't be replayed, so it must reload what it shows.</summary>
    public const string Resync = "resync";

    public const string ReadingsReceived = "readings-received";
    public const string DeviceDiscovered = "device-discovered";
    public const string DeviceChanged = "device-changed";
    public const string DeviceOnline = "device-online";
    public const string DeviceOffline = "device-offline";
    public const string DeviceForgotten = "device-forgotten";
}
