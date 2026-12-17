using System.Diagnostics;
using Homestat.Api.Ingestion;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Homestat.Api.Firmware;

public static class FirmwareReleaseEndpoints
{
    public static IEndpointRouteBuilder MapFirmwareReleaseEndpoints(this IEndpointRouteBuilder app)
    {
        var releases = app.MapGroup("/api/firmware-releases").WithTags("Firmware");

        releases.MapGet("/", (FirmwareReleaseStore store) => store.ListAsync())
            .WithName("ListFirmwareReleases")
            .WithSummary("Lists every Firmware Release, newest upload first.");

        // A Stream parameter is what makes the OpenAPI document give the body as raw bytes (format binary);
        // Accepts<byte[]> would say base64.
        releases.MapPost("/", async Task<Results<Created<FirmwareRelease>, BadRequest<ProblemDetails>, Conflict<ProblemDetails>>> (Stream body, FirmwareReleaseStore store) =>
            {
                using var buffer = new MemoryStream();
                await body.CopyToAsync(buffer);
                var image = buffer.ToArray();
                if (AppImage.ReadVersion(image) is not { } version)
                    return Refused("That file isn't an ESP32 firmware build (an ESP-IDF app image, such as build/homestat.bin).");
                // ESP-IDF's `git describe --dirty` marks a build from uncommitted changes, which no commit can reproduce.
                if (version.EndsWith("-dirty", StringComparison.Ordinal))
                    return Refused($"{version} was built from uncommitted changes. Commit them and build again.");
                return await store.UploadAsync(version, image) is { } release
                    ? TypedResults.Created($"/api/firmware-releases/{release.Id}", release)
                    : TypedResults.Conflict(new ProblemDetails { Detail = $"Firmware Release {version} is already uploaded." });
            })
            .WithName("UploadFirmwareRelease")
            .WithSummary("Uploads a firmware build, the raw .bin, as a Firmware Release. Its version is read from the build itself; a version built from uncommitted changes (ending in -dirty) or already uploaded is refused.");

        releases.MapPost("/{id:guid}/rollout", async Task<Results<Ok<FirmwareRelease>, NotFound, ValidationProblem, Conflict<ProblemDetails>, ProblemHttpResult>> (
                Guid id, StartRolloutRequest request, Rollouts rollouts, [FromServices] MqttIngestion mqtt, CancellationToken cancellationToken) =>
                await rollouts.StartAsync(id, request.TestDeviceId, (deviceId, command) => mqtt.SendUpdateCommandAsync(deviceId, command, cancellationToken)) switch
                {
                    Rollouts.StartResult.Started started => TypedResults.Ok(started.Release),
                    Rollouts.StartResult.NoSuchRelease => TypedResults.NotFound(),
                    Rollouts.StartResult.NoSuchDevice => TypedResults.ValidationProblem(
                        new Dictionary<string, string[]> { ["testDeviceId"] = ["There is no such Device."] }),
                    Rollouts.StartResult.Refused refused => TypedResults.Conflict(new ProblemDetails { Detail = refused.Reason }),
                    Rollouts.StartResult.BrokerUnreachable => TypedResults.Problem(
                        "Can't reach the MQTT broker to send the update command; try again.", statusCode: StatusCodes.Status503ServiceUnavailable),
                    var other => throw new UnreachableException($"Unhandled {other}"),
                })
            .WithName("StartRollout")
            .WithSummary("""
                Starts a Rollout of the Release on one Test Device, sending it the update command. Refused while another
                Rollout is in progress, for a Release whose Rollout failed, and for a Test Device that is offline or reports
                no Firmware Release. It passes once the Test Device has been online running the Release for the pass
                duration, and the Release becomes the Current Release. It fails, and every Admin gets a rollout-failed
                Notification, when the Test Device comes back on another version, or when it hasn't passed by the fail
                duration after the command.
                """);

        // Devices have no login: the one-time token in the update command is what lets one download.
        app.MapGet("/api/firmware/download/{deviceId}/{token}", async Task<Results<FileContentHttpResult, NotFound>> (string deviceId, string token, Rollouts rollouts) =>
                await rollouts.DownloadAsync(deviceId, token) is { } image
                    ? TypedResults.File(image, "application/octet-stream")
                    : TypedResults.NotFound())
            .AllowAnonymous()
            .WithTags("Firmware")
            .WithName("DownloadFirmwareRelease")
            .WithSummary("""
                Downloads the Firmware Release an update command sent this Device, with no login. The token works once,
                for that Device only, until 10 minutes after the command; otherwise 404.
                """);

        return app;
    }

    private static BadRequest<ProblemDetails> Refused(string detail) => TypedResults.BadRequest(new ProblemDetails { Detail = detail });
}

public sealed record StartRolloutRequest(string TestDeviceId);
