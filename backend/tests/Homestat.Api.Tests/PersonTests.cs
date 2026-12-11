using System.Net;
using System.Net.Http.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class PersonTests(Infrastructure infra)
{
    [Fact]
    public async Task A_person_is_created_subscribed_to_rooms_edited_and_deleted()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var parents = await app.CreateRoomAsync("Parents' bedroom");
        var sister = await app.CreateRoomAsync("Sister's bedroom");

        var mum = await app.CreatePersonAsync(new
        {
            name = " Mum ",
            phone = "+34 612 345 678",
            apiKey = "1234567",
            isAdmin = false,
            roomIds = new[] { parents.Id, sister.Id },
        });

        Assert.Equal(("Mum", "+34612345678", "••••67", false), (mum.Name, mum.Phone, mum.ApiKeyHint, mum.IsAdmin));
        Assert.Equal([parents.Id, sister.Id], mum.RoomIds);
        var listed = Assert.Single(await app.GetPersonsAsync());
        Assert.Equal((mum.Id, mum.Name, mum.Phone, mum.ApiKeyHint), (listed.Id, listed.Name, listed.Phone, listed.ApiKeyHint));

        // Leaving the API key out keeps the one the Person has.
        var edited = await app.EditPersonAsync(mum.Id, new { name = "Mother", phone = "+34612345679", isAdmin = true, roomIds = new[] { sister.Id } });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var mother = Assert.Single(await app.GetPersonsAsync());
        Assert.Equal(("Mother", "+34612345679", "••••67", true), (mother.Name, mother.Phone, mother.ApiKeyHint, mother.IsAdmin));
        Assert.Equal([sister.Id], mother.RoomIds);
        await app.EditPersonAsync(mum.Id, new { name = "Mother", phone = "+34612345679", apiKey = "7654321", roomIds = Array.Empty<Guid>() });
        var unsubscribed = Assert.Single(await app.GetPersonsAsync());
        Assert.Equal(("••••21", false), (unsubscribed.ApiKeyHint, unsubscribed.IsAdmin));
        Assert.Empty(unsubscribed.RoomIds);

        Assert.Equal(HttpStatusCode.NoContent, (await app.DeletePersonAsync(mum.Id)).StatusCode);
        Assert.Empty(await app.GetPersonsAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await app.DeletePersonAsync(mum.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.EditPersonAsync(mum.Id, new { name = "Mum", phone = "+34612345678" })).StatusCode);
    }

    [Fact]
    public async Task Every_change_to_a_person_is_on_the_event_stream_and_the_api_key_never_is()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await using var events = await app.OpenEventsAsync();

        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34612345678", apiKey = "9081726", roomIds = new[] { kitchen.Id } });
        Assert.Equal(dad.Id, (await events.WaitForAsync("person-created")).As<PersonView>().Id);
        // Saving the Person as they are changes nothing anyone sees, so it is not announced.
        await app.EditPersonAsync(dad.Id, new { name = "Dad", phone = "+34 612 345 678", roomIds = new[] { kitchen.Id } });
        await app.EditPersonAsync(dad.Id, new { name = "Father", phone = "+34612345678", roomIds = new[] { kitchen.Id } });
        Assert.Equal("Father", (await events.WaitForAsync("person-changed")).As<PersonView>().Name);
        // Deleting a Room takes it out of its subscribers' Rooms.
        await app.DeleteRoomAsync(kitchen.Id);
        Assert.Empty((await events.WaitForAsync("person-changed", e => e.As<PersonView>().RoomIds.Count == 0)).As<PersonView>().RoomIds);
        Assert.Empty(Assert.Single(await app.GetPersonsAsync()).RoomIds);
        await app.DeletePersonAsync(dad.Id);
        Assert.Equal(dad.Id, (await events.WaitForAsync("person-deleted")).As<PersonView>().Id);

        Assert.DoesNotContain(events.Received, e => e.Data.Contains("9081726"));
    }

    [Fact]
    public async Task A_person_that_does_not_make_sense_is_rejected_saying_which_field_is_wrong()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34612345678", apiKey = "1234567" });
        (object Person, string Field)[] cases =
        [
            (new { name = " ", phone = "+34612345678", apiKey = "1234567" }, "name"),
            (new { name = "Mum", apiKey = "1234567" }, "phone"),
            (new { name = "Mum", phone = "612345678", apiKey = "1234567" }, "phone"),
            (new { name = "Mum", phone = "+34 61x 345", apiKey = "1234567" }, "phone"),
            (new { name = "Mum", phone = "+34612345678" }, "apiKey"),
            (new { name = "Mum", phone = "+34612345678", apiKey = "1234567", roomIds = new[] { Guid.NewGuid() } }, "roomIds"),
        ];

        foreach (var (person, field) in cases)
        {
            var response = await app.PostPersonAsync(person);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemView>(TestContext.Current.CancellationToken);
            Assert.True(problem!.Errors.ContainsKey(field), $"{field} should be the problem, not {string.Join(", ", problem.Errors.Keys)}");
        }
        var badEdit = await app.EditPersonAsync(dad.Id, new { name = "Dad", phone = "nope" });
        Assert.Equal(HttpStatusCode.BadRequest, badEdit.StatusCode);
        Assert.Equal("+34612345678", Assert.Single(await app.GetPersonsAsync()).Phone);
    }

    private sealed record ValidationProblemView(Dictionary<string, string[]> Errors);
}
