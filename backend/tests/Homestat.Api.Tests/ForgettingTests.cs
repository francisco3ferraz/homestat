using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class ForgettingTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Hallway","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
        """;

    [Fact]
    public async Task A_forgotten_device_is_no_longer_listed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var forgotten = app.Device();
        await using var kept = app.Device();
        await forgotten.AnnounceAsync(Announce);
        await kept.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(forgotten.Id);
        await app.WaitForDeviceAsync(kept.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await app.ForgetDeviceAsync(forgotten.Id)).StatusCode);

        var ids = (await app.GetDevicesAsync()).Select(d => d.Id).ToList();
        Assert.DoesNotContain(forgotten.Id, ids);
        Assert.Contains(kept.Id, ids);
    }

    [Fact]
    public async Task A_forgotten_device_that_reconnects_comes_back_as_a_fresh_unassigned_device()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var hallway = await app.CreateRoomAsync("Hallway");
        var id = FakeDevice.NewId();
        await using (var device = app.Device(id))
        {
            await device.AnnounceAsync(Announce);
            await app.WaitForDeviceAsync(id);
        }
        await app.PlaceDeviceAsync(id, hallway.Id);
        await app.RenameDeviceAsync(id, "Front door");
        await app.ForgetDeviceAsync(id);

        await using var reconnected = app.Device(id);
        await reconnected.AnnounceAsync(Announce);

        var found = await app.WaitForDeviceAsync(id);
        Assert.Equal("Hallway", found.Name);
        Assert.Null(found.RoomId);
    }

    [Fact]
    public async Task A_forgotten_device_stays_forgotten_when_the_backend_restarts()
    {
        var app = await HomestatApp.StartAsync(infra);
        await using var forgotten = app.Device();
        await forgotten.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(forgotten.Id);
        await app.ForgetDeviceAsync(forgotten.Id);

        await using var restarted = await app.RestartAsync();

        // The broker replays its retained messages before anything published after the restart.
        await using var witness = restarted.Device();
        await witness.AnnounceAsync(Announce);
        await restarted.WaitForDeviceAsync(witness.Id);
        Assert.Null(await restarted.GetDeviceAsync(forgotten.Id));
    }

    [Fact]
    public async Task A_forgotten_device_that_reconnects_while_the_backend_is_down_comes_back()
    {
        var app = await HomestatApp.StartAsync(infra);
        var id = FakeDevice.NewId();
        await using (var device = app.Device(id))
        {
            await device.AnnounceAsync(Announce);
            await app.WaitForDeviceAsync(id);
        }
        await app.ForgetDeviceAsync(id);

        await using var reconnected = app.Device(id);
        await using var restarted = await app.RestartAsync(() => reconnected.AnnounceAsync(Announce));

        await restarted.WaitForDeviceAsync(id);
    }

    [Fact]
    public async Task A_forgotten_device_that_stayed_connected_comes_back_online_when_it_announces_again()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);
        await app.ForgetDeviceAsync(device.Id);

        await device.AnnounceAsync("""
            {"name":"Hallway","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":30}]}]}
            """);

        var found = await app.WaitForDeviceAsync(device.Id);
        Assert.True(found.Online);
    }

    [Fact]
    public async Task Forgetting_an_unknown_device_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        Assert.Equal(HttpStatusCode.NotFound, (await app.ForgetDeviceAsync(FakeDevice.NewId())).StatusCode);
    }
}
