using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Comparisons;

public static class ComparisonEndpoints
{
    public static IEndpointRouteBuilder MapComparisonEndpoints(this IEndpointRouteBuilder app)
    {
        var comparisons = app.MapGroup("/api/comparisons").WithTags("Comparisons");

        comparisons.MapGet("/options", async Task<Results<Ok<ComparisonOptions>, NotFound>> (string metric, ComparisonStore store) =>
                await store.OptionsAsync(metric) is { } options ? TypedResults.Ok(options) : TypedResults.NotFound())
            .WithName("GetComparisonOptions")
            .WithSummary("Lists the Rooms that have Readings for a Metric. An hour of Readings counts for the Room its Device was in when the hour began, even if the Device has since moved or been forgotten.");

        return app;
    }
}
