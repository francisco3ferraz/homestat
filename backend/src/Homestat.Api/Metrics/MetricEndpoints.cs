using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Homestat.Api.Metrics;

public static class MetricEndpoints
{
    public static IEndpointRouteBuilder MapMetricEndpoints(this IEndpointRouteBuilder app)
    {
        var metrics = app.MapGroup("/api/metrics").WithTags("Metrics");

        metrics.MapGet("/", (MetricCatalog catalog) => catalog.ListAsync())
            .WithName("ListMetrics")
            .WithSummary("Lists every Metric defined in the home, by key. The first Device to announce a Metric defines its unit and kind.");

        metrics.MapPut("/{key}/name", async Task<Results<NoContent, NotFound>> (string key, RenameMetricRequest request, MetricCatalog catalog) =>
                await catalog.RenameAsync(key, string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim())
                    ? TypedResults.NoContent()
                    : TypedResults.NotFound())
            .WithName("RenameMetric")
            .WithSummary("Overrides the display name of a Metric. An empty name goes back to the name its first Device announced.");

        app.MapGet("/api/metric-conflicts", (MetricCatalog catalog) => catalog.ListConflictsAsync())
            .WithTags("Metrics")
            .WithName("ListMetricConflicts")
            .WithSummary("Lists the open Metric Conflicts: Devices announcing a known Metric with a different unit or kind. Their Readings for that Metric are held.");

        app.MapPost("/api/metric-conflicts/{deviceId}/{metric}/resolve", async Task<Results<NoContent, NotFound, Conflict<ProblemDetails>>> (
                string deviceId, string metric, ResolveMetricConflictRequest request, MetricCatalog catalog) =>
                await catalog.ResolveConflictAsync(deviceId, metric, request.Resolution) switch
                {
                    MetricCatalog.ResolveResult.Resolved => TypedResults.NoContent(),
                    MetricCatalog.ResolveResult.KindsDiffer => TypedResults.Conflict(new ProblemDetails
                    {
                        Detail = "A Metric never changes kind. The Device stays held until it announces the Metric's kind again or uses a new Metric key.",
                    }),
                    _ => TypedResults.NotFound(),
                })
            .WithTags("Metrics")
            .WithName("ResolveMetricConflict")
            .WithSummary("""
                Resolves a Metric Conflict, releasing the Device's Readings for the Metric from then on. "adopt" gives the Metric
                the Device's unit, raising conflicts for Devices that announce the old one. "keep" keeps the Metric's unit and
                accepts the Device's as meaning the same. A conflict over kind can't be resolved: a Metric never changes kind.
                """);

        return app;
    }
}

public sealed record RenameMetricRequest(string? Name);

public sealed record ResolveMetricConflictRequest(MetricConflictResolution Resolution);
