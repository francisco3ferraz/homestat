using Homestat.Api.Metrics;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Readings;

public static class ReadingEndpoints
{
    public static IEndpointRouteBuilder MapReadingEndpoints(this IEndpointRouteBuilder app)
    {
        var readings = app.MapGroup("/api/readings").WithTags("Readings");

        readings.MapGet("/latest", async (ReadingStore store, MetricCatalog metrics) =>
            {
                // A Reading from before a Metric Conflict may be in a different unit from the one the Metric ends up with.
                var held = (await metrics.ListConflictsAsync()).Select(c => (c.DeviceId, c.Metric)).ToHashSet();
                return (await store.LatestAsync()).Where(r => !held.Contains((r.DeviceId, r.Metric))).ToList();
            })
            .WithName("ListLatestReadings")
            .WithSummary("Lists the latest Reading of each Metric of each Device, leaving out those held by an open Metric Conflict.");

        readings.MapGet("/history", async Task<Results<Ok<ReadingHistory>, NotFound, ValidationProblem>> (
                string device, string metric, DateTimeOffset from, DateTimeOffset to, ReadingStore store, MetricCatalog metrics, TimeProvider clock) =>
            {
                if (from >= to)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["The range must end after it starts."] });
                if (await store.HistoryAsync(device, metric, from, to, clock.GetUtcNow()) is not { } history)
                    return TypedResults.NotFound();
                // As with the latest Readings: those from before a Metric Conflict may be in a different unit from the one the Metric ends up with.
                var held = (await metrics.ListConflictsAsync()).Any(c => c.DeviceId == device && c.Metric == metric);
                return TypedResults.Ok(held ? history with { Readings = [], Hours = [] } : history);
            })
            .WithName("GetReadingHistory")
            .WithSummary("""
                Lists the Readings of one Metric on one Device from 'from' up to 'to'. A range of up to 24 hours within the last
                30 days gives each Reading, by the Device's clock; any other range gives hourly min, avg and max, by the backend's
                clock, which are kept after raw Readings are dropped at 30 days. Empty while a Metric Conflict holds the Metric.
                """);

        return app;
    }
}
