using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class RolloutTests(Infrastructure infra)
{
    private static readonly DateTimeOffset Start = HomestatApp.Start;
    private static readonly TimeSpan PassAfter = HomestatApp.RolloutPassAfter;

    // The SHA-256 of FirmwareImage.Build("v1.2.0"), worked out with Python's hashlib from the same layout, apart from this code.
    private const string V120Sha256 = "64306a237bcb35e11689af49056d92209a4798668746dbef36c956a1070c450e";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Starting_a_rollout_sends_the_test_device_alone_an_update_command_whose_url_serves_the_release_once()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var other = await OnlineDeviceAsync(app, "v1.1.0");

        var response = await app.StartRolloutAsync(release.Id, testDevice.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var started = release with { State = "rollout-in-progress", Rollout = new RolloutView(testDevice.Id, Start, null, null) };
        Assert.Equal(started, await response.Content.ReadFromJsonAsync<FirmwareReleaseView>(Cancel));
        Assert.Equal(started, await app.GetFirmwareReleaseAsync(release.Id));
        var command = await testDevice.WaitForUpdateCommandAsync();
        Assert.Equal(V120Sha256, command.Sha256);
        Assert.Matches($"^{Regex.Escape(HomestatApp.DownloadBaseUrl)}/api/firmware/download/{testDevice.Id}/[^/]+$", command.Url);
        var download = await testDevice.DownloadAsync(command.Url);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(FirmwareImage.Build("v1.2.0"), await download.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(HttpStatusCode.NotFound, (await testDevice.DownloadAsync(command.Url)).StatusCode);
        Assert.Single(testDevice.UpdateCommands);
        Assert.Empty(other.UpdateCommands);
    }

    [Fact]
    public async Task Another_devices_token_is_refused_and_stays_good_for_its_own_device()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var other = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        var command = await testDevice.WaitForUpdateCommandAsync();

        var stolen = await other.DownloadAsync(command.Url.Replace($"/{testDevice.Id}/", $"/{other.Id}/"));

        Assert.Equal(HttpStatusCode.NotFound, stolen.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await testDevice.DownloadAsync(command.Url)).StatusCode);
    }

    [Theory]
    [InlineData(599, HttpStatusCode.OK)]
    [InlineData(600, HttpStatusCode.NotFound)]
    public async Task The_download_url_works_for_ten_minutes(int secondsLater, HttpStatusCode expected)
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        var command = await testDevice.WaitForUpdateCommandAsync();

        app.Clock.SetUtcNow(Start.AddSeconds(secondsLater));

        Assert.Equal(expected, (await testDevice.DownloadAsync(command.Url)).StatusCode);
    }

    [Fact]
    public async Task A_rollout_passes_once_the_test_device_has_been_online_on_the_release_for_the_pass_duration()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        await testDevice.WaitForUpdateCommandAsync();

        var onRelease = Start.AddMinutes(1);
        app.Clock.SetUtcNow(onRelease);
        await RebootIntoAsync(app, testDevice, "v1.2.0");
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout!.OnReleaseSince == onRelease);
        await TalkUntilAsync(app, testDevice, onRelease + PassAfter - TimeSpan.FromSeconds(1));
        Assert.Equal("rollout-in-progress", (await app.GetFirmwareReleaseAsync(release.Id)).State);
        await TalkUntilAsync(app, testDevice, onRelease + PassAfter);

        var passed = await app.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");
        Assert.Equal(release with { State = "passed", Current = true, Rollout = new RolloutView(testDevice.Id, Start, onRelease, onRelease + PassAfter) }, passed);
    }

    [Fact]
    public async Task A_test_device_that_drops_offline_starts_the_wait_again_when_it_is_back()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        await testDevice.WaitForUpdateCommandAsync();
        var firstOnRelease = Start.AddMinutes(1);
        app.Clock.SetUtcNow(firstOnRelease);
        await RebootIntoAsync(app, testDevice, "v1.2.0");
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout!.OnReleaseSince == firstOnRelease);

        await TalkUntilAsync(app, testDevice, firstOnRelease.AddMinutes(6));
        testDevice.Drop();
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout!.OnReleaseSince is null);
        var backOnRelease = firstOnRelease.AddMinutes(8);
        app.Clock.SetUtcNow(backOnRelease);
        await testDevice.AnnounceAsync(Announce("v1.2.0"));
        await testDevice.StatusAsync("online");
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout!.OnReleaseSince == backOnRelease);
        await TalkUntilAsync(app, testDevice, firstOnRelease + PassAfter);
        Assert.Equal("rollout-in-progress", (await app.GetFirmwareReleaseAsync(release.Id)).State);
        await TalkUntilAsync(app, testDevice, backOnRelease + PassAfter);

        var passed = await app.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");
        Assert.Equal(new RolloutView(testDevice.Id, Start, backOnRelease, backOnRelease + PassAfter), passed.Rollout);
    }

    // The backend can't know whether the Test Device dropped while it was down, so the wait starts again from when it is back.
    [Fact]
    public async Task A_restarted_backend_starts_the_wait_again_from_when_it_is_back()
    {
        var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        await testDevice.WaitForUpdateCommandAsync();
        var onRelease = Start.AddMinutes(1);
        app.Clock.SetUtcNow(onRelease);
        await RebootIntoAsync(app, testDevice, "v1.2.0");
        await TalkUntilAsync(app, testDevice, onRelease.AddMinutes(5));

        // Back after the pass would have been due.
        var backAt = onRelease + PassAfter + TimeSpan.FromMinutes(1);
        await using var restarted = await app.RestartAsync(at: backAt);

        await restarted.WaitForFirmwareReleaseAsync(release.Id, r => r.Rollout!.OnReleaseSince == backAt);
        Assert.Equal("rollout-in-progress", (await restarted.GetFirmwareReleaseAsync(release.Id)).State);
        await TalkUntilAsync(restarted, testDevice, backAt + PassAfter);
        var passed = await restarted.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");
        Assert.Equal(new RolloutView(testDevice.Id, Start, backAt, backAt + PassAfter), passed.Rollout);
    }

    [Fact]
    public async Task A_rollouts_progress_goes_out_on_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var events = await app.OpenEventsAsync();

        (await app.StartRolloutAsync(release.Id, testDevice.Id)).EnsureSuccessStatusCode();
        await testDevice.WaitForUpdateCommandAsync();
        var onRelease = Start.AddMinutes(1);
        app.Clock.SetUtcNow(onRelease);
        await RebootIntoAsync(app, testDevice, "v1.2.0");
        await TalkUntilAsync(app, testDevice, onRelease + PassAfter);
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");

        await events.WaitForAsync("firmware-release-changed", e => e.As<FirmwareReleaseView>().State == "passed");
        Assert.Equal(
            [
                release with { State = "rollout-in-progress", Rollout = new RolloutView(testDevice.Id, Start, null, null) },
                release with { State = "rollout-in-progress", Rollout = new RolloutView(testDevice.Id, Start, onRelease, null) },
                release with { State = "passed", Current = true, Rollout = new RolloutView(testDevice.Id, Start, onRelease, onRelease + PassAfter) },
            ],
            events.Received.Where(e => e.Type == "firmware-release-changed").Select(e => e.As<FirmwareReleaseView>()));
    }

    [Fact]
    public async Task A_passed_rollout_makes_its_release_the_current_release_in_place_of_the_last()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var first = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var second = await app.UploadedFirmwareReleaseAsync("v1.3.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await PassRolloutAsync(app, first, testDevice);
        await using var events = await app.OpenEventsAsync();

        await PassRolloutAsync(app, second, testDevice);

        var releases = await app.GetFirmwareReleasesAsync();
        Assert.Equal([("v1.3.0", "passed", true), ("v1.2.0", "passed", false)], releases.Select(r => (r.Version, r.State, r.Current)));
        var noLongerCurrent = await events.WaitForAsync("firmware-release-changed", e => e.As<FirmwareReleaseView>().Id == first.Id);
        Assert.Equal(releases[1], noLongerCurrent.As<FirmwareReleaseView>());
    }

    [Fact]
    public async Task Starting_a_rollout_is_refused_while_another_is_in_progress()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var inProgress = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        var next = await app.UploadedFirmwareReleaseAsync("v1.3.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        await using var other = await OnlineDeviceAsync(app, "v1.1.0");
        (await app.StartRolloutAsync(inProgress.Id, testDevice.Id)).EnsureSuccessStatusCode();

        var response = await app.StartRolloutAsync(next.Id, other.Id);

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, "A Rollout of v1.2.0 is in progress; only one Rollout runs at a time.");
        Assert.Equal(next, await app.GetFirmwareReleaseAsync(next.Id));
        Assert.Empty(other.UpdateCommands);
    }

    [Fact]
    public async Task Starting_a_rollout_is_refused_for_an_offline_test_device()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");
        testDevice.Drop();
        await app.WaitForDeviceAsync(testDevice.Id, d => !d.Online);

        var response = await app.StartRolloutAsync(release.Id, testDevice.Id);

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, "That Device is offline, so it would miss the update command.");
        Assert.Equal(release, await app.GetFirmwareReleaseAsync(release.Id));
    }

    [Fact]
    public async Task Starting_a_rollout_is_refused_for_a_test_device_that_reports_no_release()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, firmware: null);

        var response = await app.StartRolloutAsync(release.Id, testDevice.Id);

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, "That Device reports no Firmware Release, so it can't show that it took this one.");
        Assert.Equal(release, await app.GetFirmwareReleaseAsync(release.Id));
        Assert.Empty(testDevice.UpdateCommands);
    }

    [Fact]
    public async Task Starting_a_rollout_is_refused_for_a_test_device_already_running_the_release()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.2.0");

        var response = await app.StartRolloutAsync(release.Id, testDevice.Id);

        await AssertRefusedAsync(response, HttpStatusCode.Conflict, "That Device already runs v1.2.0, so it can't show that it took it.");
        Assert.Equal(release, await app.GetFirmwareReleaseAsync(release.Id));
        Assert.Empty(testDevice.UpdateCommands);
    }

    [Fact]
    public async Task Starting_a_rollout_of_an_unknown_release_or_on_an_unknown_device_is_refused()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var release = await app.UploadedFirmwareReleaseAsync("v1.2.0");
        await using var testDevice = await OnlineDeviceAsync(app, "v1.1.0");

        Assert.Equal(HttpStatusCode.NotFound, (await app.StartRolloutAsync(Guid.NewGuid(), testDevice.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.StartRolloutAsync(release.Id, FakeDevice.NewId())).StatusCode);
        Assert.Equal(release, await app.GetFirmwareReleaseAsync(release.Id));
    }

    [Theory]
    [InlineData("Firmware:DownloadBaseUrl",
        "Firmware:DownloadBaseUrl is not set: the backend's address as Devices see it, such as http://192.168.1.10:8080, which update commands point them at.")]
    [InlineData("Firmware:RolloutPassAfter",
        "Firmware:RolloutPassAfter is not set: how long a Test Device must stay online on a Firmware Release for its Rollout to pass, such as 00:10:00.")]
    [InlineData("Firmware:RolloutFailAfter",
        "Firmware:RolloutFailAfter is not set: how long after its update command a Rollout that hasn't passed fails, such as 00:20:00.")]
    public async Task The_backend_refuses_to_start_without_a_rollout_setting(string setting, string message)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => HomestatApp.StartAsync(infra, unset: setting));

        Assert.Equal(message, refused.Message);
    }

    private static string Announce(string? firmware) => $$"""
        {"name":"Bedside",{{(firmware is null ? "" : $"\"firmware\":\"{firmware}\",")}}"sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static async Task<FakeDevice> OnlineDeviceAsync(HomestatApp app, string? firmware)
    {
        var device = await app.AnnouncedDeviceAsync(Announce(firmware));
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);
        return device;
    }

    // As a Device that takes an update does: it resets, so the broker publishes its last-will, then connects again
    // announcing the new version.
    private static async Task RebootIntoAsync(HomestatApp app, FakeDevice device, string version)
    {
        device.Drop();
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        await device.AnnounceAsync(Announce(version));
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online && d.Firmware == version);
    }

    private static async Task PassRolloutAsync(HomestatApp app, FirmwareReleaseView release, FakeDevice testDevice)
    {
        var commands = testDevice.UpdateCommands.Count;
        var started = await app.StartRolloutAsync(release.Id, testDevice.Id);
        Assert.True(started.IsSuccessStatusCode, await started.Content.ReadAsStringAsync());
        await Eventually.Get(() => Task.FromResult(testDevice.UpdateCommands.Count > commands ? testDevice : null), "the update command");
        await RebootIntoAsync(app, testDevice, release.Version);
        await TalkUntilAsync(app, testDevice, app.Clock.GetUtcNow() + PassAfter);
        await app.WaitForFirmwareReleaseAsync(release.Id, r => r.State == "passed");
    }

    // Moves the clock on to the given time a minute at a time, the Device sending Readings at each step, as a real one
    // does every 30 s: the backend takes a Device quiet for 2 minutes to be offline.
    private static async Task TalkUntilAsync(HomestatApp app, FakeDevice device, DateTimeOffset until)
    {
        while (app.Clock.GetUtcNow() < until)
        {
            var next = app.Clock.GetUtcNow().AddMinutes(1);
            await app.PublishReadingsAsync(device, next < until ? next : until, """{"temperature":21}""");
        }
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(detail, (await response.Content.ReadFromJsonAsync<ProblemView>(Cancel))!.Detail);
    }
}
