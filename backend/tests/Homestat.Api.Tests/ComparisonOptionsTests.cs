using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class ComparisonOptionsTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Thermometer","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;

    [Fact]
    public async Task A_moved_device_leaves_its_old_room_listed_and_adds_the_new_one_from_the_first_hour_it_began_there()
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
    public async Task An_unknown_metric_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        Assert.Equal(HttpStatusCode.NotFound, (await app.GetComparisonOptionsResponseAsync("m_" + FakeDevice.NewId())).StatusCode);
    }
}
