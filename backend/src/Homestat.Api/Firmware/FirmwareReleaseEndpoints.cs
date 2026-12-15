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

        return app;
    }

    private static BadRequest<ProblemDetails> Refused(string detail) => TypedResults.BadRequest(new ProblemDetails { Detail = detail });
}
