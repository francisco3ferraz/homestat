namespace Homestat.Api.Notifications;

/// <summary>Writes each WhatsApp to the log instead of sending it, for development and simulated homes.</summary>
public sealed class ConsoleNotifier(ILogger<ConsoleNotifier> log) : INotifier
{
    public TimeSpan Spacing => TimeSpan.Zero;

    public Task<SendResult> SendAsync(string phone, string apiKey, string text, CancellationToken cancellationToken)
    {
        log.LogInformation("WhatsApp to {Phone}: {Text}", phone, text);
        return Task.FromResult(SendResult.Sent);
    }
}
