namespace Homestat.Api.Live;

public static class LiveEventTypes
{
    /// <summary>Tells the client it may have missed events that can't be replayed, so it must reload what it shows.</summary>
    public const string Resync = "resync";

    public const string ReadingsReceived = "readings-received";
    public const string RoomCreated = "room-created";
    public const string RoomChanged = "room-changed";
    public const string RoomDeleted = "room-deleted";
    public const string PersonCreated = "person-created";
    public const string PersonChanged = "person-changed";
    public const string PersonDeleted = "person-deleted";
    public const string NotificationQueued = "notification-queued";
    public const string NotificationChanged = "notification-changed";
    public const string DeviceDiscovered = "device-discovered";
    public const string DeviceChanged = "device-changed";
    public const string DeviceOnline = "device-online";
    public const string DeviceOffline = "device-offline";
    public const string DeviceForgotten = "device-forgotten";
    public const string MetricDefined = "metric-defined";
    public const string MetricChanged = "metric-changed";
    public const string MetricConflictRaised = "metric-conflict-raised";
    public const string MetricConflictResolved = "metric-conflict-resolved";
    public const string AlertPending = "alert-pending";
    public const string AlertFired = "alert-fired";
    public const string AlertResolved = "alert-resolved";

    /// <summary>A Pending Alert ended before it fired, so it leaves the Alert log.</summary>
    public const string AlertCancelled = "alert-cancelled";

    public const string AlertRuleCreated = "alert-rule-created";
    public const string AlertRuleChanged = "alert-rule-changed";
    public const string AlertRuleDeleted = "alert-rule-deleted";
    public const string SystemStatusChanged = "system-status-changed";
    public const string FirmwareReleaseUploaded = "firmware-release-uploaded";
    public const string FirmwareReleaseChanged = "firmware-release-changed";
}
