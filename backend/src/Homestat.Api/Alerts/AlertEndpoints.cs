using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Alerts;

public static class AlertEndpoints
{
    private const int MaxResolved = 1000;

    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/alerts", async Task<Results<Ok<IReadOnlyList<Alert>>, ValidationProblem>> (AlertService alerts, int resolved = 200) =>
                resolved is < 0 or > MaxResolved
                    ? TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["resolved"] = [$"List between 0 and {MaxResolved} Resolved Alerts."] })
                    : TypedResults.Ok(await alerts.ListAsync(resolved)))
            .WithTags("Alerts")
            .WithName("ListAlerts")
            .WithSummary("""
                The Alert log: every Pending and Firing Alert, and the latest Resolved ones ('resolved' of them, 200 by default),
                newest first. A Pending Alert that is cancelled, because its condition stopped holding before it fired, leaves the log.
                """);

        return app;
    }
}
