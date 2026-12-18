using Homestat.Api.Devices;

namespace Homestat.Api.Firmware;

/// <summary>
/// Passes a Rollout once its Test Device has stayed online on the Release long enough, and fails one that hasn't passed
/// in time, while nothing else happens.
/// </summary>
public sealed class RolloutMonitor(Rollouts rollouts, DeviceRegistry devices, TimeProvider clock, ILogger<RolloutMonitor> log) : BackgroundService
{
    // Often, as the end-to-end tests pass Rollouts after a few seconds; the checks are small queries.
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await rollouts.RestartWaitAsync();
        using var timer = new PeriodicTimer(Every, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                if (await rollouts.PassDueAsync() is var (previous, current))
                    await devices.PublishOutdatedChangesAsync(previous, current);
                await rollouts.FailDueAsync();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Failed to check whether the Rollout in progress has passed or failed");
            }
        }
    }
}
