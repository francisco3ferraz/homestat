using System.Net;
using System.Text.RegularExpressions;
using Homestat.Api.Tests.Harness;
using static Homestat.Api.Tests.Harness.RolloutSteps;

namespace Homestat.Api.Tests;

public sealed class OutdatedDeviceTests(Infrastructure infra)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_device_reporting_a_release_other_than_the_current_release_is_outdated_once_there_is_one()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var current = await OnlineDeviceAsync(app, "v1.2.0");
        await using var older = await OnlineDeviceAsync(app, "v1.1.0");
        await using var newer = await OnlineDeviceAsync(app, "v1.3.0");
        await using var noRelease = await OnlineDeviceAsync(app, firmware: null);
        FakeDevice[] devices = [testDevice, current, older, newer, noRelease];
        Assert.Equal([false, false, false, false, false], await OutdatedAsync(app, devices));
        await using var events = await app.OpenEventsAsync();

        await PassRolloutAsync(app, release, testDevice);

        // The stream says so for each Device that became Outdated, and only for those.
        await events.WaitForAsync("device-changed", older.Id, e => e.As<DeviceView>().Outdated);
        await events.WaitForAsync("device-changed", newer.Id, e => e.As<DeviceView>().Outdated);
        Assert.Equal([false, false, true, true, false], await OutdatedAsync(app, devices));
        Assert.DoesNotContain(events.About(current.Id).Concat(events.About(noRelease.Id)), e => e.Type == "device-changed");
    }

    [Fact]
    public async Task A_new_current_release_makes_devices_on_the_last_one_outdated_and_those_already_on_it_not()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var first = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        var second = await app.UploadedFirmwareReleaseAsync("v1.3.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var onFirst = await OnlineDeviceAsync(app, "v1.2.0");
        await using var onSecond = await OnlineDeviceAsync(app, "v1.3.0");
        await PassRolloutAsync(app, first, testDevice);
        await app.WaitForDeviceAsync(onSecond.Id, d => d.Outdated);
        await using var events = await app.OpenEventsAsync();

        await PassRolloutAsync(app, second, testDevice);

        await events.WaitForAsync("device-changed", onFirst.Id, e => e.As<DeviceView>().Outdated);
        await events.WaitForAsync("device-changed", onSecond.Id, e => !e.As<DeviceView>().Outdated);
        await events.WaitForAsync("device-changed", testDevice.Id, e => e.As<DeviceView>() is { Firmware: "v1.3.0", Outdated: false });
        Assert.Equal([false, true, false], await OutdatedAsync(app, testDevice, onFirst, onSecond));
    }

    [Fact]
    public async Task Updating_a_device_sends_it_alone_a_command_for_the_current_release_and_it_stops_being_outdated_once_it_announces_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await PassRolloutAsync(app, await app.UploadedFirmwareReleaseAsync("v1.2.0"), testDevice);
        await using var device = await OnlineDeviceAsync(app, "v1.1.0");
        await using var other = await OnlineDeviceAsync(app, "v1.1.0");
        await using var events = await app.OpenEventsAsync();

        var response = await app.UpdateDeviceAsync(device.Id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var command = await device.WaitForUpdateCommandAsync();
        Assert.Equal(V120Sha256, command.Sha256);
        Assert.Matches($"^{Regex.Escape(HomestatApp.DownloadBaseUrl)}/api/firmware/download/{device.Id}/[^/]+$", command.Url);
        var download = await device.DownloadAsync(command.Url);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(FirmwareImage.Build("v1.2.0"), await download.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(HttpStatusCode.NotFound, (await device.DownloadAsync(command.Url)).StatusCode);
        Assert.Single(device.UpdateCommands);
        Assert.Empty(other.UpdateCommands);
        Assert.Single(testDevice.UpdateCommands);
        Assert.True((await app.GetDeviceAsync(device.Id))!.Outdated);

        await device.AnnounceAsync(Announce("v1.2.0"));

        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>() is { Firmware: "v1.2.0", Outdated: false });
        Assert.Equal([false, true], await OutdatedAsync(app, device, other));
    }

    // On a broker of its own, as updating every Outdated Device would reach the Devices of tests running alongside.
    [Fact]
    public async Task Updating_all_outdated_devices_sends_each_online_one_its_own_command_and_no_other_device_any()
    {
        await using var own = await infra.WithOwnBrokerAsync();
        await using var app = await HomestatApp.StartAsync(own);
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await PassRolloutAsync(app, await app.UploadedFirmwareReleaseAsync("v1.2.0"), testDevice);
        await using var older = await OnlineDeviceAsync(app, "v1.1.0");
        await using var newer = await OnlineDeviceAsync(app, "v1.3.0");
        await using var current = await OnlineDeviceAsync(app, "v1.2.0");
        await using var noRelease = await OnlineDeviceAsync(app, firmware: null);
        await using var offline = await OnlineDeviceAsync(app, "v1.1.0");
        await offline.StatusAsync("offline");
        await app.WaitForDeviceAsync(offline.Id, d => !d.Online);

        var response = await app.UpdateOutdatedDevicesAsync();

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        foreach (var device in new[] { older, newer })
        {
            var command = await device.WaitForUpdateCommandAsync();
            Assert.Equal(V120Sha256, command.Sha256);
            Assert.Equal(HttpStatusCode.OK, (await device.DownloadAsync(command.Url)).StatusCode);
            Assert.Single(device.UpdateCommands);
        }
        Assert.Single(testDevice.UpdateCommands);
        // Still connected, so a command sent to it would have arrived.
        Assert.Empty(offline.UpdateCommands);
        Assert.Empty(current.UpdateCommands);
        Assert.Empty(noRelease.UpdateCommands);
    }

    [Fact]
    public async Task Updates_are_refused_while_a_rollout_is_in_progress()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await PassRolloutAsync(app, await app.UploadedFirmwareReleaseAsync("v1.2.0"), testDevice);
        await using var outdated = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync((await app.UploadedFirmwareReleaseAsync("v1.3.0")).Id, testDevice.Id)).EnsureSuccessStatusCode();

        const string Reason = "A Rollout of v1.3.0 is in progress; no other Device can be updated until it ends.";
        await AssertRefusedAsync(await app.UpdateDeviceAsync(outdated.Id), HttpStatusCode.Conflict, Reason);
        await AssertRefusedAsync(await app.UpdateOutdatedDevicesAsync(), HttpStatusCode.Conflict, Reason);
        Assert.Empty(outdated.UpdateCommands);
    }

    [Fact]
    public async Task Updates_are_refused_when_there_is_no_current_release()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var device = await OnlineDeviceAsync(app, "v1.1.0");

        const string Reason = "There is no Current Release to update to; a Rollout has to pass first.";
        await AssertRefusedAsync(await app.UpdateDeviceAsync(device.Id), HttpStatusCode.Conflict, Reason);
        await AssertRefusedAsync(await app.UpdateOutdatedDevicesAsync(), HttpStatusCode.Conflict, Reason);
        Assert.Empty(device.UpdateCommands);
    }

    [Fact]
    public async Task Updating_a_device_that_is_offline_reports_no_release_or_runs_the_current_release_is_refused()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await PassRolloutAsync(app, await app.UploadedFirmwareReleaseAsync("v1.2.0"), testDevice);
        await using var offline = await OnlineDeviceAsync(app, "v1.1.0");
        await offline.StatusAsync("offline");
        await app.WaitForDeviceAsync(offline.Id, d => !d.Online);
        await using var noRelease = await OnlineDeviceAsync(app, firmware: null);
        await using var current = await OnlineDeviceAsync(app, "v1.2.0");

        await AssertRefusedAsync(await app.UpdateDeviceAsync(offline.Id), HttpStatusCode.Conflict, "That Device is offline, so it would miss the update command.");
        await AssertRefusedAsync(await app.UpdateDeviceAsync(noRelease.Id), HttpStatusCode.Conflict, "That Device reports no Firmware Release, so it can't be updated from here.");
        await AssertRefusedAsync(await app.UpdateDeviceAsync(current.Id), HttpStatusCode.Conflict, "That Device already runs the Current Release, v1.2.0.");
        Assert.Equal([true, false, false], await OutdatedAsync(app, offline, noRelease, current));
        Assert.Equal(HttpStatusCode.NotFound, (await app.UpdateDeviceAsync(FakeDevice.NewId())).StatusCode);
        Assert.Empty(offline.UpdateCommands);
        Assert.Empty(noRelease.UpdateCommands);
        Assert.Empty(current.UpdateCommands);
    }

    private static async Task<IEnumerable<bool>> OutdatedAsync(HomestatApp app, params FakeDevice[] devices)
    {
        var listed = await app.GetDevicesAsync();
        return devices.Select(device => listed.Single(d => d.Id == device.Id).Outdated).ToList();
    }
}
