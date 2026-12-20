using Homestat.Api.Ingestion;
using Homestat.Api.Metrics;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Homestat.Api.Devices;

public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder app)
    {
        var devices = app.MapGroup("/api/devices").WithTags("Devices");

        devices.MapGet("/", (DeviceRegistry registry) => registry.ListAsync())
            .WithName("ListDevices")
            .WithSummary("Lists every discovered Device with its Room, Sensors, Metrics, online state, last-seen time, the Firmware Release it reports running and whether that makes it an Outdated Device.");

        devices.MapDelete("/{id}", async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
                string id, DeviceRegistry registry, MetricCatalog metrics, [FromServices] MqttIngestion mqtt, CancellationToken cancellationToken) =>
            {
                if (!await registry.IsDiscoveredAsync(id))
                    return TypedResults.NotFound();
                // The broker would otherwise replay the Device's last announce and bring it back whenever the backend restarts.
                if (!await mqtt.ClearRetainedAnnounceAsync(id, cancellationToken))
                    return TypedResults.Problem("Can't reach the MQTT broker to forget the Device; try again.", statusCode: StatusCodes.Status503ServiceUnavailable);
                if (!await registry.ForgetAsync(id))
                    return TypedResults.NotFound();
                await metrics.ForgetDeviceAsync(id);
                return TypedResults.NoContent();
            })
            .WithName("ForgetDevice")
            .WithSummary("Forgets a Device, with its Room and name. If it announces again it comes back as a new Unassigned Device.");

        devices.MapPut("/{id}/room", async Task<Results<NoContent, NotFound, ValidationProblem>> (string id, PlaceDeviceRequest request, DeviceRegistry registry) =>
                await registry.PlaceAsync(id, request.RoomId) switch
                {
                    DeviceRegistry.PlaceResult.Placed => TypedResults.NoContent(),
                    DeviceRegistry.PlaceResult.NoSuchRoom => TypedResults.ValidationProblem(
                        new Dictionary<string, string[]> { ["roomId"] = ["There is no such Room."] }),
                    _ => TypedResults.NotFound(),
                })
            .WithName("PlaceDevice")
            .WithSummary("Places a Device in a Room, moving it out of any Room it was in.");

        devices.MapDelete("/{id}/room", async Task<Results<NoContent, NotFound>> (string id, DeviceRegistry registry) =>
                await registry.UnplaceAsync(id) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("UnplaceDevice")
            .WithSummary("Takes a Device out of its Room, making it an Unassigned Device.");

        devices.MapPut("/{id}/name", async Task<Results<NoContent, NotFound>> (string id, RenameDeviceRequest request, DeviceRegistry registry) =>
                await registry.RenameAsync(id, string.IsNullOrWhiteSpace(request.Name) ? null : request.Name.Trim())
                    ? TypedResults.NoContent()
                    : TypedResults.NotFound())
            .WithName("RenameDevice")
            .WithSummary("Gives a Device a friendly name that its announces won't overwrite. An empty name goes back to the name the Device announces.");

        return app;
    }
}

public sealed record PlaceDeviceRequest(Guid RoomId);

public sealed record RenameDeviceRequest(string? Name);
