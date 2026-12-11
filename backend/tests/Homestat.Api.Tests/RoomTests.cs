using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class RoomTests(Infrastructure infra)
{
    [Fact]
    public async Task A_room_can_be_created_renamed_and_deleted()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var created = await app.CreateRoomAsync("Kitchen");
        Assert.Equal("Kitchen", created.Name);
        Assert.Equal([created], await app.GetRoomsAsync());

        var renamed = await app.RenameRoomAsync(created.Id, "Kitchen & pantry");
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal([created with { Name = "Kitchen & pantry" }], await app.GetRoomsAsync());

        var deleted = await app.DeleteRoomAsync(created.Id);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await app.GetRoomsAsync());
    }

    [Fact]
    public async Task Rooms_are_listed_by_name()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await app.CreateRoomAsync("Office");
        await app.CreateRoomAsync("bathroom");
        await app.CreateRoomAsync("Attic");

        Assert.Equal(["Attic", "bathroom", "Office"], (await app.GetRoomsAsync()).Select(r => r.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_room_needs_a_name(string name)
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.PostRoomAsync(name);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await app.GetRoomsAsync());
    }

    [Fact]
    public async Task Two_rooms_cannot_share_a_name()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");

        Assert.Equal(HttpStatusCode.Conflict, (await app.PostRoomAsync("kitchen ")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.RenameRoomAsync(office.Id, "KITCHEN")).StatusCode);
        Assert.Equal(["Kitchen", "Office"], (await app.GetRoomsAsync()).Select(r => r.Name));
    }

    [Fact]
    public async Task Renaming_or_deleting_an_unknown_room_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var unknown = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await app.RenameRoomAsync(unknown, "Attic")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.DeleteRoomAsync(unknown)).StatusCode);
    }

    [Fact]
    public async Task Creating_renaming_and_deleting_a_room_is_on_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var events = await app.OpenEventsAsync();

        var kitchen = await app.CreateRoomAsync("Kitchen");
        Assert.Equal(kitchen, (await events.WaitForAsync("room-created")).As<RoomView>());
        await app.RenameRoomAsync(kitchen.Id, "Pantry");
        Assert.Equal(kitchen with { Name = "Pantry" }, (await events.WaitForAsync("room-changed")).As<RoomView>());
        // Renaming it to the name it has changes nothing, so nothing is announced.
        await app.RenameRoomAsync(kitchen.Id, "Pantry");
        await app.DeleteRoomAsync(kitchen.Id);

        Assert.Equal(kitchen.Id, (await events.WaitForAsync("room-deleted")).As<RoomView>().Id);
        Assert.Single(events.Received, e => e.Type == "room-changed");
    }
}
