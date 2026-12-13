namespace Homestat.Api.Status;

/// <summary>Whether the backend can do its job: its connections, how Notifications are getting out, and what is running.</summary>
public sealed record SystemStatus(BrokerConnection Broker, DatabaseConnection Database, NotificationQueueStatus Notifications, BackendInfo Backend);

/// <param name="Since">When the backend last connected or lost the connection; its start time until it first connects.</param>
public sealed record BrokerConnection(bool Connected, DateTimeOffset Since);

public sealed record DatabaseConnection(bool Connected);

/// <param name="FailedLast24Hours">Notifications that failed for good in the last 24 hours.</param>
/// <param name="LastDeliveredAt">When a Notification was last delivered, if ever.</param>
public sealed record NotificationQueueStatus(int Queued, int Retrying, int FailedLast24Hours, DateTimeOffset? LastDeliveredAt);

public sealed record BackendInfo(string Version, DateTimeOffset StartedAt);
