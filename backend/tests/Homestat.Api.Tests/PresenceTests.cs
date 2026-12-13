using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class PresenceTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Hallway","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
        """;

    [Fact]
    public async Task Status_messages_update_the_online_state()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);

        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);

        await device.StatusAsync("offline");
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
    }

    [Fact]
    public async Task A_device_is_last_seen_when_the_backend_last_heard_from_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();

        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));
        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id, d => d.LastSeenAt == HomestatApp.Start.AddMinutes(1));

        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(2));
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.LastSeenAt == HomestatApp.Start.AddMinutes(2));

        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(3));
        await device.ReadingsAsync(HomestatApp.Start, """{"motion":true}""");
        await app.WaitForDeviceAsync(device.Id, d => d.LastSeenAt == HomestatApp.Start.AddMinutes(3));
    }

    [Fact]
    public async Task Retained_state_replayed_by_the_broker_does_not_count_as_seen()
    {
        await using var device = infra.Device();
        await device.AnnounceAsync(Announce);
        await device.StatusAsync("online");

        await using var app = await HomestatApp.StartAsync(infra);

        var found = await app.WaitForDeviceAsync(device.Id, d => d.Online);
        Assert.Null(found.LastSeenAt);
    }

    [Fact]
    public async Task An_offline_status_does_not_count_as_seen_because_the_broker_sends_it_on_a_dropped_connection()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);

        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(5));
        await device.StatusAsync("offline");

        var found = await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        Assert.Equal(HomestatApp.Start, found.LastSeenAt);
    }

    [Fact]
    public async Task A_device_silent_for_two_minutes_goes_offline_and_comes_back_on_its_next_message()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);
        await using var events = await app.OpenEventsAsync();

        app.Clock.SetUtcNow(HomestatApp.Start.AddSeconds(100));
        await device.ReadingsAsync(HomestatApp.Start, """{"motion":true}""");
        await app.WaitForDeviceAsync(device.Id, d => d.LastSeenAt == HomestatApp.Start.AddSeconds(100));
        app.Clock.SetUtcNow(HomestatApp.Start.AddSeconds(200));
        Assert.True((await app.GetDeviceAsync(device.Id))!.Online);

        app.Clock.SetUtcNow(HomestatApp.Start.AddSeconds(230));
        var offline = await events.WaitForAsync("device-offline", device.Id);
        Assert.False(offline.As<DeviceView>().Online);
        Assert.False((await app.GetDeviceAsync(device.Id))!.Online);

        await device.ReadingsAsync(HomestatApp.Start, """{"motion":false}""");
        // The stream can still deliver the device-online of the Device's first connection, so wait for the one this
        // message causes.
        var online = await events.WaitForAsync("device-online", device.Id, e => e.As<DeviceView>().LastSeenAt == HomestatApp.Start.AddSeconds(230));
        Assert.True(online.As<DeviceView>().Online);
    }

    [Fact]
    public async Task A_status_that_arrives_before_the_announce_still_counts()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();

        await device.StatusAsync("online");
        await device.AnnounceAsync(Announce);

        await app.WaitForDeviceAsync(device.Id, d => d.Online);
    }
}
