namespace Homestat.Api.Notifications;

/// <summary>Sends queued Notifications one at a time, spaced out for the channel, retrying failures with backoff.</summary>
public sealed class NotificationDispatcher(NotificationQueue queue, INotifier notifier, TimeProvider clock, ILogger<NotificationDispatcher> log)
    : BackgroundService
{
    /// <summary>Tries before a Notification that keeps failing for now is given up on, about 15 minutes after the first.</summary>
    public const int MaxAttempts = 6;

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);

    // How often to look for retries and spaced-out sends that have come due; a new Notification wakes the dispatcher at once.
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        var ticking = TickAsync(timer, stoppingToken);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await SendDueAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    log.LogError(ex, "Failed to send queued Notifications");
                }
                await queue.WaitForWorkAsync(stoppingToken);
            }
        }
        finally
        {
            await ticking.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task TickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        while (await timer.WaitForNextTickAsync(stoppingToken))
            queue.Wake();
    }

    private async Task SendDueAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            var now = clock.GetUtcNow();
            if (now < _lastTry + notifier.Spacing || await queue.NextDueAsync(now) is not { } due)
                return;
            if (due.Recipient is not { } recipient)
            {
                await queue.RecordAsync(due.Id, NotificationStatus.Failed, due.Attempts, "The Person was deleted before it was sent.", null, null);
                continue;
            }

            SendResult result;
            try
            {
                result = await notifier.SendAsync(recipient.Phone, recipient.ApiKey, due.Text, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                result = SendResult.Transient(ex.Message);
            }
            _lastTry = now;

            var attempts = due.Attempts + 1;
            var (status, nextAttemptAt) = result.Outcome switch
            {
                SendOutcome.Sent => (NotificationStatus.Sent, (DateTimeOffset?)null),
                SendOutcome.TransientFailure when attempts < MaxAttempts => (NotificationStatus.Retrying, now + FirstRetry * Math.Pow(2, attempts - 1)),
                _ => (NotificationStatus.Failed, null),
            };
            await queue.RecordAsync(due.Id, status, attempts, result.Error, nextAttemptAt, status == NotificationStatus.Sent ? now : null);
        }
    }
}
