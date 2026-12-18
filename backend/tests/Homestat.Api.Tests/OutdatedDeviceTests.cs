using Homestat.Api.Tests.Harness;
using static Homestat.Api.Tests.Harness.RolloutSteps;

namespace Homestat.Api.Tests;

public sealed class OutdatedDeviceTests(Infrastructure infra)
{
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
    private static async Task<IEnumerable<bool>> OutdatedAsync(HomestatApp app, params FakeDevice[] devices)
    {
        var listed = await app.GetDevicesAsync();
        return devices.Select(device => listed.Single(d => d.Id == device.Id).Outdated).ToList();
    }
}
