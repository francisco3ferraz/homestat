using Dapper;
using Npgsql;

namespace Homestat.Api.Readings;

// Runs on the backend's clock rather than as TimescaleDB jobs, which follow the database's clock instead.
public sealed class ReadingRetention(NpgsqlDataSource db, TimeProvider clock, ILogger<ReadingRetention> log) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        do
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Failed to summarize or drop raw Readings");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var conn = await db.OpenConnectionAsync(cancellationToken);

        // Every hour still held raw is summarized before any is dropped. The refresh skips hours that aren't over yet, and
        // must start no earlier than the oldest raw Reading: refreshing an hour whose Readings are gone would empty its summary.
        var oldestHour = await conn.ExecuteScalarAsync<DateTime?>("select time_bucket(interval '1 hour', min(received_at)) from readings");
        if (oldestHour is { } start && now - start >= Every)
            await conn.ExecuteAsync("call refresh_continuous_aggregate('readings_hourly', @start::timestamptz, @now::timestamptz)", new { start, now });

        var cutoff = now - ReadingStore.RawRetention;
        var dropped = await conn.ExecuteScalarAsync<int>("select count(*)::int from drop_chunks('readings', older_than => @cutoff::timestamptz)", new { cutoff });
        if (dropped > 0)
            log.LogInformation("Dropped raw Readings received before {Cutoff}", cutoff);
    }
}
