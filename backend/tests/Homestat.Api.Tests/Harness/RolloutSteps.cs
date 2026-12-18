using System.Net;
using System.Net.Http.Json;

namespace Homestat.Api.Tests.Harness;

/// <summary>What the tests of Rollouts and those of updating Outdated Devices both do.</summary>
public static class RolloutSteps
{
    // The SHA-256 of FirmwareImage.Build("v1.2.0"), worked out with Python's hashlib from the same layout, apart from this code.
    public const string V120Sha256 = "64306a237bcb35e11689af49056d92209a4798668746dbef36c956a1070c450e";

    // What the Test Device reports while it stays online.
    public const string Temperature = """{"temperature":21}""";

    public static string Announce(string? firmware) => $$"""
        {"name":"Bedside",{{(firmware is null ? "" : $"\"firmware\":\"{firmware}\",")}}"sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    public static async Task<FakeDevice> OnlineDeviceAsync(HomestatApp app, string? firmware)
    {
        var device = await app.AnnouncedDeviceAsync(Announce(firmware));
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);
        return device;
    }

    // As a Device that takes an update does: it resets, so the broker publishes its last-will, then connects again
    // announcing the new version. The backend shows the Device online a moment before its Rollout notes the time, so
    // this waits for the Rollout: moving the clock sooner would start the wait late.
    public static async Task RebootIntoAsync(HomestatApp app, FakeDevice device, FirmwareReleaseView release)
    {
        device.Drop();
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        await device.AnnounceAsync(Announce(release.Version));
        await device.StatusAsync("online");
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout?.OnReleaseSince is not null);
    }

    public static async Task PassRolloutAsync(HomestatApp app, FirmwareReleaseView release, FakeDevice testDevice)
    {
        var commands = testDevice.UpdateCommands.Count;
        var started = await app.StartRolloutAsync(release.Id, testDevice.Id);
        Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync());
        await Eventually.Get(() => Task.FromResult(testDevice.UpdateCommands.Count > commands ? testDevice : null), "the update command");
        await RebootIntoAsync(app, testDevice, release);
        await app.TalkUntilAsync(testDevice, Temperature, app.Clock.GetUtcNow() + HomestatApp.RolloutPassAfter);
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");
    }

    public static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(detail, (await response.Content.ReadFromJsonAsync<ProblemView>(TestContext.Current.CancellationToken))!.Detail);
    }
}
