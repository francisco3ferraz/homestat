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
            .WithSummary("Lists the Rooms that have Readings for a Metric, and the months, Seasons and years with Readings in any of them. An hour of Readings counts for the Room its Device was in when the hour began, even if the Device has since moved or been forgotten.");

        comparisons.MapGet("/", async Task<Results<Ok<Comparison>, ValidationProblem, NotFound>> (
                string metric, Guid[] room, string[] period, ComparisonStore store) =>
            {
                if (room.Length == 0)
                    return Problem("room", "Choose at least one Room.");
                var periods = period.Select(store.StartedPeriod).OfType<Period>().ToList();
                if (periods.Count != period.Length)
                    return Problem("period", "Give months, Seasons or years that have started, such as 2026-12, 2026-winter or 2026.");
                if (periods.DistinctBy(p => p.Kind).Count() > 1)
                    return Problem("period", "Choose only months, only Seasons or only years.");
                if (periods.Count is < 2 or > 5 || periods.Distinct().Count() != periods.Count)
                    return Problem("period", "Choose two to five different Periods.");
                return await store.CompareAsync(metric, room, periods) is { } comparison ? TypedResults.Ok(comparison) : TypedResults.NotFound();
            })
            .WithName("GetComparison")
            .WithSummary("""
                Compares a Metric in each 'room' over two to five 'period's of one kind: months such as 2026-12, Seasons such as 2026-winter,
                named by the year they start in, or years such as 2026. They start at midnight in the home's timezone. Each hour with Readings
                counts equally in an average. For a yes/no Metric that is the share of yes, from 0 to 1, and there is no minimum or maximum.
                Today never counts, and while one of the Periods is under way the figures of them all cover only as many days as it has
                completed.
                """);

        return app;
    }

    private static ValidationProblem Problem(string field, string problem) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [problem] });
}
