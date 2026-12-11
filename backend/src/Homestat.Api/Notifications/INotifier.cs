namespace Homestat.Api.Notifications;

/// <summary>Sends one WhatsApp to one Person. The channel behind it can be swapped without touching the queue.</summary>
public interface INotifier
{
    /// <summary>How long to wait between sends, so the channel's rate limit never refuses one.</summary>
    TimeSpan Spacing { get; }

    /// <param name="phone">In international format, e.g. +34612345678.</param>
    /// <param name="apiKey">The Person's own key for the channel.</param>
    Task<SendResult> SendAsync(string phone, string apiKey, string text, CancellationToken cancellationToken);
}

public enum SendOutcome
{
    Sent,
    /// <summary>It may work if tried again later, e.g. the channel is down or busy.</summary>
    TransientFailure,
    /// <summary>Trying again won't help, e.g. the API key is wrong.</summary>
    PermanentFailure,
}

public sealed record SendResult(SendOutcome Outcome, string? Error = null)
{
    public static readonly SendResult Sent = new(SendOutcome.Sent);

    public static SendResult Transient(string error) => new(SendOutcome.TransientFailure, error);

    public static SendResult Permanent(string error) => new(SendOutcome.PermanentFailure, error);
}
