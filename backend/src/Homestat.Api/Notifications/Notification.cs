using System.Text.Json.Serialization;

namespace Homestat.Api.Notifications;

/// <summary>One WhatsApp to one Person, with how its delivery is going.</summary>
/// <param name="PersonId">Null once the Person has been deleted; the Notification stays in the log under their name.</param>
/// <param name="PersonName">The Person's name when the Notification was queued.</param>
/// <param name="Attempts">How many times sending it has been tried.</param>
/// <param name="LastError">Why the last try failed, while retrying or once failed.</param>
/// <param name="NextAttemptAt">When it will next be tried, while queued or retrying.</param>
/// <param name="AlertId">The Alert it is about; null for a test Notification.</param>
public sealed record Notification(
    Guid Id,
    Guid? PersonId,
    string PersonName,
    NotificationSubject Subject,
    string Text,
    NotificationStatus Status,
    int Attempts,
    string? LastError,
    DateTimeOffset QueuedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? SentAt,
    Guid? AlertId);

[JsonConverter(typeof(JsonStringEnumConverter<NotificationSubject>))]
public enum NotificationSubject
{
    /// <summary>Sent from the dashboard to check the Person's CallMeBot opt-in works.</summary>
    [JsonStringEnumMemberName("test")] Test,
    [JsonStringEnumMemberName("alert-fired")] AlertFired,
    /// <summary>The Alert ended: its condition cleared, or a change such as moving its Device ended it.</summary>
    [JsonStringEnumMemberName("alert-resolved")] AlertResolved,
    /// <summary>The Alert is still Firing, and its rule asks to remind.</summary>
    [JsonStringEnumMemberName("alert-reminder")] AlertReminder,
}

[JsonConverter(typeof(JsonStringEnumConverter<NotificationStatus>))]
public enum NotificationStatus
{
    [JsonStringEnumMemberName("queued")] Queued,
    /// <summary>A try failed in a way that may pass; it will be tried again at nextAttemptAt.</summary>
    [JsonStringEnumMemberName("retrying")] Retrying,
    [JsonStringEnumMemberName("sent")] Sent,
    /// <summary>It will never be sent: a try failed for good, every retry failed, or the Person was deleted.</summary>
    [JsonStringEnumMemberName("failed")] Failed,
}
