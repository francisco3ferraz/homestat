namespace Homestat.Api.Readings;

public static class ReadingEndpoints
{
    public static IEndpointRouteBuilder MapReadingEndpoints(this IEndpointRouteBuilder app)
    {
        var readings = app.MapGroup("/api/readings").WithTags("Readings");

        readings.MapGet("/latest", (ReadingStore store) => store.LatestAsync())
            .WithName("ListLatestReadings")
            .WithSummary("Lists the latest Reading of each Metric of each Device.");

        return app;
    }
}
