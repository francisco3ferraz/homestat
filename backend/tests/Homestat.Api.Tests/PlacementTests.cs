using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class PlacementTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Thermometer","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    [Fact]
    public async Task A_device_can_be_placed_moved_and_unplaced()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        var discovered = await app.WaitForDeviceAsync(device.Id);
        Assert.Null(discovered.RoomId);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");

        Assert.Equal(HttpStatusCode.NoContent, (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).StatusCode);
        Assert.Equal(kitchen.Id, (await app.GetDeviceAsync(device.Id))!.RoomId);

        Assert.Equal(HttpStatusCode.NoContent, (await app.PlaceDeviceAsync(device.Id, office.Id)).StatusCode);
        Assert.Equal(office.Id, (await app.GetDeviceAsync(device.Id))!.RoomId);

        Assert.Equal(HttpStatusCode.NoContent, (await app.UnplaceDeviceAsync(device.Id)).StatusCode);
        Assert.Null((await app.GetDeviceAsync(device.Id))!.RoomId);
    }

    [Fact]
    public async Task Deleting_a_room_turns_its_devices_into_unassigned_devices()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var inKitchen = app.Device();
        await using var inOffice = app.Device();
        await inKitchen.AnnounceAsync(Announce);
        await inOffice.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(inKitchen.Id);
        await app.WaitForDeviceAsync(inOffice.Id);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        await app.PlaceDeviceAsync(inKitchen.Id, kitchen.Id);
        await app.PlaceDeviceAsync(inOffice.Id, office.Id);

        await app.DeleteRoomAsync(kitchen.Id);

        var devices = await app.GetDevicesAsync();
        Assert.Null(devices.Single(d => d.Id == inKitchen.Id).RoomId);
        Assert.Equal(office.Id, devices.Single(d => d.Id == inOffice.Id).RoomId);
    }

    [Fact]
    public async Task A_device_cannot_be_placed_in_a_room_that_does_not_exist()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id);

        var response = await app.PlaceDeviceAsync(device.Id, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null((await app.GetDeviceAsync(device.Id))!.RoomId);
    }

    [Fact]
    public async Task Placing_or_unplacing_an_undiscovered_device_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await using var silent = app.Device();

        Assert.Equal(HttpStatusCode.NotFound, (await app.PlaceDeviceAsync(silent.Id, kitchen.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.UnplaceDeviceAsync(silent.Id)).StatusCode);
    }

    [Fact]
    public async Task A_device_can_be_given_a_friendly_name_and_have_it_cleared()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await app.RenameDeviceAsync(device.Id, " Fridge top ")).StatusCode);
        Assert.Equal("Fridge top", (await app.GetDeviceAsync(device.Id))!.Name);

        Assert.Equal(HttpStatusCode.NoContent, (await app.RenameDeviceAsync(device.Id, null)).StatusCode);
        Assert.Equal("Thermometer", (await app.GetDeviceAsync(device.Id))!.Name);
    }

    [Fact]
    public async Task A_device_that_reboots_and_announces_again_keeps_its_room_and_name()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var office = await app.CreateRoomAsync("Office");
        var id = FakeDevice.NewId();
        await using (var device = app.Device(id))
        {
            await device.AnnounceAsync(Announce);
            await app.WaitForDeviceAsync(id);
        }
        await app.PlaceDeviceAsync(id, office.Id);
        await app.RenameDeviceAsync(id, "Desk");

        await using var rebooted = app.Device(id);
        await rebooted.AnnounceAsync("""
            {"name":"Thermometer v2","sensors":[{"key":"bme280","metrics":[{"key":"pressure","name":"Pressure","unit":"hPa","kind":"numeric","interval":30}]}]}
            """);

        var found = await app.WaitForDeviceAsync(id, d => d.Sensors.Any(s => s.Key == "bme280"));
        Assert.Equal("Desk", found.Name);
        Assert.Equal(office.Id, found.RoomId);
    }
}
