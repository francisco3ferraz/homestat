using System.Net;
using Homestat.Api.Tests.Harness;
using static Homestat.Api.Tests.Harness.Announces;

namespace Homestat.Api.Tests;

public sealed class ComparisonOptionsTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Thermometer","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;

    [Fact]
    public async Task A_moved_device_leaves_its_old_room_listed_and_adds_the_new_one_once_an_hour_begins_there()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));

        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));

        (await app.PlaceDeviceAsync(device.Id, office.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(30), """{"temperature":21}""");
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));

        await app.PublishReadingsAsync(device, Start.AddMinutes(70), """{"temperature":21}""");
        Assert.Equal([kitchen, office], await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task Readings_received_while_a_device_was_unassigned_count_for_no_room()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");

        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));

        (await app.UnplaceDeviceAsync(device.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(70), """{"temperature":21}""");
        app.Clock.SetUtcNow(Start.AddMinutes(130));
        (await app.PlaceDeviceAsync(device.Id, office.Id)).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));

        await app.PublishReadingsAsync(device, Start.AddMinutes(190), """{"temperature":21}""");
        Assert.Equal([office], await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task Only_rooms_with_readings_for_the_metric_are_listed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var thermometer = await app.AnnouncedDeviceAsync(Announce);
        await using var motionSensor = await app.AnnouncedDeviceAsync("""
            {"name":"Hallway","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
            """);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var hallway = await app.CreateRoomAsync("Hallway");
        (await app.PlaceDeviceAsync(thermometer.Id, kitchen.Id)).EnsureSuccessStatusCode();
        (await app.PlaceDeviceAsync(motionSensor.Id, hallway.Id)).EnsureSuccessStatusCode();

        await app.PublishReadingsAsync(thermometer, Start.AddMinutes(10), """{"temperature":21}""");
        await app.PublishReadingsAsync(motionSensor, Start.AddMinutes(11), """{"motion":false}""");

        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));
        Assert.Equal([hallway], await app.GetComparableRoomsAsync("motion"));
    }

    [Fact]
    public async Task A_room_stays_listed_after_its_device_is_forgotten_and_replaced()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await using var replacement = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");

        (await app.ForgetDeviceAsync(device.Id)).EnsureSuccessStatusCode();
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));

        (await app.PlaceDeviceAsync(replacement.Id, kitchen.Id)).EnsureSuccessStatusCode();
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task A_forgotten_device_discovered_again_starts_fresh_and_can_be_placed_in_another_room()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");
        (await app.ForgetDeviceAsync(device.Id)).EnsureSuccessStatusCode();

        app.Clock.SetUtcNow(Start.AddHours(3));
        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id);
        (await app.PlaceDeviceAsync(device.Id, office.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddHours(3).AddMinutes(10), """{"temperature":19}""");

        Assert.Equal([kitchen, office], await app.GetComparableRoomsAsync("temperature"));
        var history = await app.GetHistoryAsync(device.Id, "temperature", Start.AddDays(-6), Start.AddDays(1));
        Assert.Equal([new HourView(Start.AddHours(3), 19, 19, 19)], history.Hours);
    }

    [Fact]
    public async Task Readings_received_after_a_device_is_forgotten_dont_count_for_the_room_it_was_in()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        (await app.ForgetDeviceAsync(device.Id)).EnsureSuccessStatusCode();

        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id);
        await app.PublishReadingsAsync(device, Start.AddMinutes(70), """{"temperature":21}""");

        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task A_deleted_room_is_no_longer_listed_and_its_device_can_be_placed_in_another()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");

        (await app.DeleteRoomAsync(kitchen.Id)).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));

        // A new Room of the same name doesn't take over the deleted one's past.
        var newKitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, newKitchen.Id)).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync("temperature"));

        await app.PublishReadingsAsync(device, Start.AddMinutes(70), """{"temperature":21}""");
        Assert.Equal([newKitchen], await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task A_room_stays_listed_once_its_raw_readings_are_dropped()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":21}""");

        app.Clock.SetUtcNow(Start.AddDays(31));
        await app.Logs.WaitForAsync(e => e.Message.StartsWith("Dropped raw Readings received before"), "raw Readings to be dropped");

        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));
    }

    [Fact]
    public async Task Readings_held_by_an_open_metric_conflict_dont_get_a_room_listed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        // Its own Metric key: every backend under test hears the retained announces of tests running alongside it.
        var key = "m_" + FakeDevice.NewId();
        await using var first = await app.AnnouncedDeviceAsync(TwoMetrics(key, "°C"));
        await using var device = await app.AnnouncedDeviceAsync(TwoMetrics(key, "C"));
        await app.WaitForConflictAsync(device.Id, key);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // Humidity isn't held, so the helper sees this message stored.
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), $$"""{"{{key}}":20,"humidity":40}""");
        Assert.Empty(await app.GetComparableRoomsAsync(key));

        (await app.ResolveConflictAsync(device.Id, key, "keep")).EnsureSuccessStatusCode();
        Assert.Empty(await app.GetComparableRoomsAsync(key));
        await app.PublishReadingsAsync(device, Start.AddMinutes(20), $$"""{"{{key}}":20}""");
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync(key));
    }

    [Fact]
    public async Task Readings_from_before_a_metric_conflict_dont_get_a_room_listed_while_it_is_open()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = "m_" + FakeDevice.NewId();
        await using var device = await app.AnnouncedDeviceAsync(TwoMetrics(key, "°C"));
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), $$"""{"{{key}}":20}""");
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync(key));

        await device.AnnounceAsync(TwoMetrics(key, "°F"));
        await app.WaitForConflictAsync(device.Id, key);

        Assert.Empty(await app.GetComparableRoomsAsync(key));
    }

    [Fact]
    public async Task An_unknown_metric_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        Assert.Equal(HttpStatusCode.NotFound, (await app.GetComparisonOptionsResponseAsync("m_" + FakeDevice.NewId())).StatusCode);
    }
}
