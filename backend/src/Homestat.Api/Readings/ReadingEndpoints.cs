using Homestat.Api.Metrics;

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

        return app;
    }
}
