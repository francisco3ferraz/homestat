namespace Homestat.Api.Devices;

/// <summary>
/// Marks a Device offline once it has gone quiet, for Devices whose connection dropped without the broker noticing, and
/// tells the Admins about a Device that stays offline.
/// </summary>
public sealed class PresenceMonitor(DeviceRegistry devices, TimeProvider clock, ILogger<PresenceMonitor> log) : BackgroundService
{
    private static readonly TimeSpan Silence = TimeSpan.FromMinutes(2);

    // Long enough that a reboot or a brief Wi-Fi drop doesn't wake anyone.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // While the backend was down it heard nothing from anyone, so a Device's silence counts only from when it started listening.
        var listeningSince = clock.GetUtcNow();
        using var timer = new PeriodicTimer(Every, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var now = clock.GetUtcNow();
                if (now - Silence >= listeningSince)
                    await devices.MarkSilentOfflineAsync(now - Silence);
                await devices.NotifyLongOfflineAsync(now - Grace);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Failed to check which Devices have gone quiet");
            }
        }
    }
}
