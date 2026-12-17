using System.Net;
using System.Net.Http.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class FirmwareReleaseTests(Infrastructure infra)
{
    private const string NotAnAppImage = "That file isn't an ESP32 firmware build (an ESP-IDF app image, such as build/homestat.bin).";

    [Fact]
    public async Task An_uploaded_release_has_the_version_its_image_holds_its_sha256_and_upload_time()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.2.0"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var release = (await response.Content.ReadFromJsonAsync<FirmwareReleaseView>(TestContext.Current.CancellationToken))!;
        // The SHA-256 was worked out with Python's hashlib from the same layout, apart from this code.
        Assert.Equal(
            new FirmwareReleaseView(release.Id, "v1.2.0", "64306a237bcb35e11689af49056d92209a4798668746dbef36c956a1070c450e", HomestatApp.Start, "never-rolled-out", false, null),
            release);
        Assert.Equal([release], await app.GetFirmwareReleasesAsync());
    }

    [Fact]
    public async Task Releases_are_listed_newest_first()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.3.0"));
        app.Clock.Advance(TimeSpan.FromHours(1));
        await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.2.0"));
        app.Clock.Advance(TimeSpan.FromHours(1));
        await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.4.0"));

        var releases = await app.GetFirmwareReleasesAsync();

        Assert.Equal(["v1.4.0", "v1.2.0", "v1.3.0"], releases.Select(r => r.Version));
        Assert.Equal([HomestatApp.Start.AddHours(2), HomestatApp.Start.AddHours(1), HomestatApp.Start], releases.Select(r => r.UploadedAt));
    }

    private static readonly Dictionary<string, byte[]> NotAppImages = new()
    {
        ["empty"] = [],
        ["text"] = "This is not firmware."u8.ToArray(),
        ["wrong image magic"] = FirmwareImage.Build("v1.2.0", imageMagic: 0xE8),
        ["built for an ESP32-S3"] = FirmwareImage.Build("v1.2.0", chipId: 0x0009),
        ["no app descriptor"] = FirmwareImage.Build("v1.2.0", descriptorMagic: 0),
        ["empty version"] = FirmwareImage.Build(""),
        ["version with no end"] = FirmwareImage.Build(new string('a', 32)),
        ["cut short in the version"] = FirmwareImage.Build("v1.2.0")[..52],
    };

    [Theory]
    [InlineData("empty")]
    [InlineData("text")]
    [InlineData("wrong image magic")]
    [InlineData("built for an ESP32-S3")]
    [InlineData("no app descriptor")]
    [InlineData("empty version")]
    [InlineData("version with no end")]
    [InlineData("cut short in the version")]
    public async Task A_file_that_is_not_an_esp32_app_image_is_refused(string file)
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.UploadFirmwareReleaseAsync(NotAppImages[file]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(NotAnAppImage, (await response.Content.ReadFromJsonAsync<ProblemView>(TestContext.Current.CancellationToken))!.Detail);
        Assert.Empty(await app.GetFirmwareReleasesAsync());
    }

    [Fact]
    public async Task A_version_already_uploaded_is_refused()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var first = await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.2.0"));
        app.Clock.Advance(TimeSpan.FromHours(1));

        // Another build under the same version: only the version can tell they clash.
        var rebuilt = FirmwareImage.Build("v1.2.0");
        rebuilt[^1] = 1;
        var response = await app.UploadFirmwareReleaseAsync(rebuilt);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Firmware Release v1.2.0 is already uploaded.",
            (await response.Content.ReadFromJsonAsync<ProblemView>(TestContext.Current.CancellationToken))!.Detail);
        Assert.Equal([(await first.Content.ReadFromJsonAsync<FirmwareReleaseView>(TestContext.Current.CancellationToken))!], await app.GetFirmwareReleasesAsync());
    }

    [Fact]
    public async Task A_version_built_from_uncommitted_changes_is_refused()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.2.0-3-g1a2b3c4-dirty"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("v1.2.0-3-g1a2b3c4-dirty was built from uncommitted changes. Commit them and build again.",
            (await response.Content.ReadFromJsonAsync<ProblemView>(TestContext.Current.CancellationToken))!.Detail);
        Assert.Empty(await app.GetFirmwareReleasesAsync());
    }

    [Fact]
    public async Task Uploading_a_release_is_on_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var events = await app.OpenEventsAsync();

        var response = await app.UploadFirmwareReleaseAsync(FirmwareImage.Build("v1.2.0"));

        var release = (await response.Content.ReadFromJsonAsync<FirmwareReleaseView>(TestContext.Current.CancellationToken))!;
        Assert.Equal(release, (await events.WaitForAsync("firmware-release-uploaded")).As<FirmwareReleaseView>());
    }
}
