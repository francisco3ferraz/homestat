namespace Homestat.Api.Devices;

public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/devices", (DeviceRegistry registry) => registry.ListAsync())
            .WithTags("Devices")
            .WithName("ListDevices")
            .WithSummary("Lists every discovered Device with its Sensors, Metrics, online state and last-seen time.");
        return app;
    }
}
