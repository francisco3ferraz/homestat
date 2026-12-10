using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class EventStreamTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Kitchen","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    [Fact]
    public async Task Reconnecting_with_the_last_event_id_replays_only_the_events_missed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        string lastSeen;
        await using (var events = await app.OpenEventsAsync())
        {
            await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":20}}""");
            lastSeen = (await events.WaitForAsync("readings-received", device.Id)).Id!;
        }

        await device.ReadingsAsync("""{"ts":1796904030000,"values":{"temperature":21}}""");
        await app.WaitForLatestReadingsAsync(device.Id, r => r.Single().Value.GetDouble() == 21);
        await device.ReadingsAsync("""{"ts":1796904060000,"values":{"temperature":22}}""");
        await app.WaitForLatestReadingsAsync(device.Id, r => r.Single().Value.GetDouble() == 22);

        await using var resumed = await app.OpenEventsAsync(lastSeen);
        await resumed.WaitForAsync("readings-received", device.Id, e => e.As<List<ReadingView>>().Single().Value.GetDouble() == 22);
        Assert.Equal([21.0, 22.0], resumed.About(device.Id).Select(e => e.As<List<ReadingView>>().Single().Value.GetDouble()));
    }

    [Fact]
    public async Task A_client_whose_missed_events_cant_be_replayed_is_told_to_resync()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        await using var events = await app.OpenEventsAsync("an-id-from-before-a-restart:42");

        await events.WaitForAsync("resync");
    }

    [Fact]
    public async Task A_new_client_is_told_to_resync_so_it_loads_the_home_and_carries_on_from_there()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        string resyncId;
        await using (var events = await app.OpenEventsAsync())
            resyncId = (await events.WaitForAsync("resync")).Id!;

        await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":20}}""");
        await app.WaitForLatestReadingsAsync(device.Id, r => r.Count == 1);

        await using var resumed = await app.OpenEventsAsync(resyncId);
        await resumed.WaitForAsync("readings-received", device.Id);
        Assert.DoesNotContain(resumed.Received, e => e.Type == "resync");
    }

    [Fact]
    public async Task A_device_announcing_for_the_first_time_is_discovered_and_after_that_changed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var events = await app.OpenEventsAsync();
        await using var device = app.Device();

        await device.AnnounceAsync(Announce);
        var discovered = (await events.WaitForAsync("device-discovered", device.Id)).As<DeviceView>();
        Assert.Equal("Kitchen", discovered.Name);
        Assert.Equal("temperature", discovered.Sensors.Single().Metrics.Single().Key);

        await device.AnnounceAsync("""{"name":"Pantry","sensors":[]}""");
        var changed = (await events.WaitForAsync("device-changed", device.Id)).As<DeviceView>();
        Assert.Equal("Pantry", changed.Name);
        Assert.Empty(changed.Sensors);
        Assert.Single(events.About(device.Id), e => e.Type == "device-discovered");
    }

    [Fact]
    public async Task A_device_going_online_and_offline_is_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await using var events = await app.OpenEventsAsync();
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));

        await device.StatusAsync("online");
        var online = (await events.WaitForAsync("device-online", device.Id)).As<DeviceView>();
        Assert.True(online.Online);
        Assert.Equal(HomestatApp.Start.AddMinutes(1), online.LastSeenAt);

        await device.StatusAsync("offline");
        var offline = (await events.WaitForAsync("device-offline", device.Id)).As<DeviceView>();
        Assert.False(offline.Online);
    }

    [Fact]
    public async Task A_status_from_a_device_that_hasnt_announced_isnt_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var events = await app.OpenEventsAsync();
        await using var device = app.Device();

        await device.StatusAsync("online");
        await device.AnnounceAsync(Announce);

        Assert.True((await events.WaitForAsync("device-discovered", device.Id)).As<DeviceView>().Online);
        Assert.DoesNotContain(events.About(device.Id), e => e.Type == "device-online");
    }

    [Fact]
    public async Task Repeating_the_same_status_is_a_change_not_another_online()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await using var events = await app.OpenEventsAsync();
        await device.StatusAsync("online");
        await events.WaitForAsync("device-online", device.Id);
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));

        await device.StatusAsync("online");

        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>().LastSeenAt == HomestatApp.Start.AddMinutes(1));
        Assert.Single(events.About(device.Id), e => e.Type == "device-online");
    }

    [Fact]
    public async Task Readings_from_a_device_that_hasnt_announced_arent_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var events = await app.OpenEventsAsync();
        await using var stranger = app.Device();
        await using var device = await app.AnnouncedDeviceAsync(Announce);

        await stranger.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":20}}""");
        await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":21}}""");

        await events.WaitForAsync("readings-received", device.Id);
        Assert.Empty(events.About(stranger.Id));
    }

    [Fact]
    public async Task Placing_and_renaming_a_device_through_the_api_is_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await using var events = await app.OpenEventsAsync();

        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>().RoomId == kitchen.Id);

        (await app.RenameDeviceAsync(device.Id, "Fridge")).EnsureSuccessStatusCode();
        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>().Name == "Fridge");

        (await app.UnplaceDeviceAsync(device.Id)).EnsureSuccessStatusCode();
        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>() is { RoomId: null, Name: "Fridge" });
    }

    [Fact]
    public async Task After_concurrent_changes_the_last_event_about_a_device_matches_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await using var events = await app.OpenEventsAsync();

        var renames = await Task.WhenAll(Enumerable.Range(1, 20).Select(i => app.RenameDeviceAsync(device.Id, $"Name {i}")));
        Assert.All(renames, r => r.EnsureSuccessStatusCode());

        await Eventually.Get(() => Task.FromResult(events.About(device.Id).Count(e => e.Type == "device-changed") == 20 ? "" : null),
            "an event for each rename");
        var final = (await app.GetDeviceAsync(device.Id))!.Name;
        Assert.Equal(final, events.About(device.Id).Last().As<DeviceView>().Name);
    }

    [Fact]
    public async Task Deleting_a_room_changes_its_devices_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await using var events = await app.OpenEventsAsync();

        (await app.DeleteRoomAsync(kitchen.Id)).EnsureSuccessStatusCode();

        await events.WaitForAsync("device-changed", device.Id, e => e.As<DeviceView>().RoomId is null);
    }

    [Fact]
    public async Task Forgetting_a_device_is_on_the_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await using var events = await app.OpenEventsAsync();

        (await app.ForgetDeviceAsync(device.Id)).EnsureSuccessStatusCode();

        await events.WaitForAsync("device-forgotten", device.Id);
    }
}
