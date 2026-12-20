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
            .WithSummary("Lists the Rooms that have Readings for a Metric, and the months with Readings in any of them. An hour of Readings counts for the Room its Device was in when the hour began, even if the Device has since moved or been forgotten.");

        comparisons.MapGet("/", async Task<Results<Ok<Comparison>, ValidationProblem, NotFound>> (
                string metric, Guid[] room, string[] period, ComparisonStore store) =>
            {
                if (room.Length == 0)
                    return Problem("room", "Choose at least one Room.");
                var months = period.Select(store.StartedMonth).OfType<DateOnly>().ToList();
                if (months.Count != period.Length)
                    return Problem("period", "Give months that have started, such as 2026-12.");
                if (months.Count is < 2 or > 5 || months.Distinct().Count() != months.Count)
                    return Problem("period", "Choose two to five different months.");
                return await store.CompareAsync(metric, room, months) is { } comparison ? TypedResults.Ok(comparison) : TypedResults.NotFound();
            })
            .WithName("GetComparison")
            .WithSummary("""
                Compares a Metric in each 'room' over two to five 'period's: months such as 2026-12, which start at midnight in the home's
                timezone. Each hour with Readings counts equally in an average. Today never counts, and while one of the months is under way
                the figures of them all cover only as many days as it has completed.
                """);

        return app;
    }

    private static ValidationProblem Problem(string field, string problem) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [problem] });
}
