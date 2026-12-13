using System.Net;
using System.Net.Http.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class RoomSubscriberTests(Infrastructure infra)
{
    [Fact]
    public async Task Setting_a_rooms_subscribers_shows_in_each_persons_rooms()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { office.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222" });

        var response = await app.SetRoomSubscribersAsync(kitchen.Id, mum.Id, dad.Id);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var persons = (await app.GetPersonsAsync()).ToDictionary(p => p.Name, p => p.RoomIds);
        Assert.Equal([kitchen.Id, office.Id], persons["Mum"]);
        Assert.Equal([kitchen.Id], persons["Dad"]);
    }

    [Fact]
    public async Task Removing_one_person_leaves_the_others_untouched()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { kitchen.Id, office.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222", roomIds = new[] { kitchen.Id } });

        await app.SetRoomSubscribersAsync(kitchen.Id, dad.Id);

        var persons = (await app.GetPersonsAsync()).ToDictionary(p => p.Name, p => p.RoomIds);
        Assert.Equal([office.Id], persons["Mum"]);
        Assert.Equal([kitchen.Id], persons["Dad"]);
        await app.SetRoomSubscribersAsync(kitchen.Id);
        Assert.All(await app.GetPersonsAsync(), p => Assert.DoesNotContain(kitchen.Id, p.RoomIds));
    }

    [Fact]
    public async Task An_unknown_person_or_room_is_rejected_and_changes_nothing()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { kitchen.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222" });

        var unknownPerson = await app.SetRoomSubscribersAsync(kitchen.Id, dad.Id, Guid.NewGuid());
        var unknownRoom = await app.SetRoomSubscribersAsync(Guid.NewGuid(), mum.Id);

        Assert.Equal(HttpStatusCode.BadRequest, unknownPerson.StatusCode);
        var problem = await unknownPerson.Content.ReadFromJsonAsync<ValidationProblemView>(TestContext.Current.CancellationToken);
        Assert.Equal(["personIds"], problem!.Errors.Keys);
        Assert.Equal(HttpStatusCode.NotFound, unknownRoom.StatusCode);
        var persons = (await app.GetPersonsAsync()).ToDictionary(p => p.Name, p => p.RoomIds);
        Assert.Equal([kitchen.Id], persons["Mum"]);
        Assert.Empty(persons["Dad"]);
    }

    [Fact]
    public async Task Only_persons_whose_rooms_changed_are_announced()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { kitchen.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222", roomIds = new[] { kitchen.Id } });
        var me = await app.CreatePersonAsync(new { name = "Me", phone = "+34600000003", apiKey = "3333333" });
        await app.CreatePersonAsync(new { name = "Sister", phone = "+34600000004", apiKey = "4444444" });
        await using var events = await app.OpenEventsAsync();

        // Mum stays, Dad leaves, I join and my sister stays out.
        await app.SetRoomSubscribersAsync(kitchen.Id, mum.Id, me.Id);
        // An event the stream gets after the subscribers' ones, so none of theirs can still be on its way.
        await app.CreateRoomAsync("Office");
        await events.WaitForAsync("room-created");

        var announced = events.Received.Where(e => e.Type == "person-changed").Select(e => e.As<PersonView>()).ToList();
        Assert.Equal([("Dad", 0), ("Me", 1)], announced.Select(p => (p.Name, p.RoomIds.Count)).Order());
    }

    [Fact]
    public async Task An_alert_fired_before_the_change_still_tells_its_original_recipients_when_it_resolves()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { kitchen.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222" });
        await using var device = await app.AnnouncedDeviceAsync("""
            {"name":"Fridge","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
            """);
        await app.PlaceDeviceAsync(device.Id, kitchen.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = new { @operator = "greater-than", threshold = 30 } });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, HomestatApp.Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        await app.SetRoomSubscribersAsync(kitchen.Id, dad.Id);
        await app.PublishReadingsAsync(device, HomestatApp.Start.AddSeconds(30), """{"temperature":20}""");
        await app.PublishReadingsAsync(device, HomestatApp.Start.AddSeconds(90), """{"temperature":20}""");
        await events.WaitForAsync("alert-resolved", device.Id);

        var told = await app.GetNotificationsAsync($"?alertId={alert.Id}");
        Assert.Equal([("Mum", "alert-fired"), ("Mum", "alert-resolved")], told.Select(n => (n.PersonName, n.Subject)).Order());
    }

    private sealed record ValidationProblemView(Dictionary<string, string[]> Errors);
}
