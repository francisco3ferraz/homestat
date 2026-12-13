namespace Homestat.Api.Status;

public static class StatusEndpoints
{
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", (SystemStatusMonitor monitor) => TypedResults.Ok(monitor.Current))
            .WithTags("Status")
            .WithName("GetSystemStatus")
            .WithSummary("""
                Whether the backend is connected to the broker (and since when) and to the database, the Notification queue's queued and
                retrying counts, how many failed for good in the last 24 hours and when one was last delivered, and the backend's version
                and start time.
                """);

        return app;
    }
}
