namespace Homestat.Api.Alerts;

/// <summary>Tells the Alert Service that time has passed, so a Firing Alert gets its reminders while no Readings arrive.</summary>
public sealed class AlertTicker(AlertService alerts, TimeProvider clock, ILogger<AlertTicker> log) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await alerts.TickAsync();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Failed to evaluate Alerts as time passed");
            }
        }
    }
}
