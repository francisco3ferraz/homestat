using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class AlertRuleTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Kitchen","sensors":[
          {"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]},
          {"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
        """;

    [Fact]
    public async Task A_room_rule_covering_chosen_rooms_is_created_and_listed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("temperature");
        var kitchen = await app.CreateRoomAsync("Kitchen");

        var created = await app.CreateAlertRuleAsync(new
        {
            metric = "temperature",
            roomIds = new[] { kitchen.Id },
            condition = new { @operator = "greater-than", threshold = 30 },
            sustainSeconds = 60,
            reminderSeconds = 600,
        });

        Assert.Equal(new AlertRuleView(created.Id, "temperature", null, false, null!, new ConditionView("greater-than", 30, null, null), 60, 600, true),
            WithoutRooms(created));
        Assert.Equal([kitchen.Id], created.RoomIds);
        var listed = Assert.Single(await app.GetAlertRulesAsync());
        Assert.Equal(WithoutRooms(created), WithoutRooms(listed));
        Assert.Equal([kitchen.Id], listed.RoomIds);
    }

    [Fact]
    public async Task A_device_rule_and_a_room_rule_covering_all_rooms_are_created()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("motion");

        var deviceRule = await app.CreateAlertRuleAsync(new { metric = "motion", deviceId = device.Id, condition = new { @operator = "is-yes" } });
        var everywhere = await app.CreateAlertRuleAsync(new
        {
            metric = "temperature",
            allRooms = true,
            condition = new { @operator = "outside", min = 16, max = 26, threshold = 99 },
        });

        Assert.Equal(new AlertRuleView(deviceRule.Id, "motion", device.Id, false, null!, new ConditionView("is-yes", null, null, null), 0, null, true),
            WithoutRooms(deviceRule));
        Assert.Empty(deviceRule.RoomIds);
        // An outside condition has no single threshold, so one sent along is dropped.
        Assert.Equal(new AlertRuleView(everywhere.Id, "temperature", null, true, null!, new ConditionView("outside", null, 16, 26), 0, null, true),
            WithoutRooms(everywhere));
        Assert.Empty(everywhere.RoomIds);
        Assert.Equal([deviceRule.Id, everywhere.Id], (await app.GetAlertRulesAsync()).Select(r => r.Id));
    }

    [Fact]
    public async Task A_rule_can_be_edited_disabled_enabled_and_deleted()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("temperature");
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var rule = await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = new { @operator = "greater-than", threshold = 30 } });

        var edited = await app.EditAlertRuleAsync(rule.Id, new
        {
            metric = "temperature",
            roomIds = new[] { kitchen.Id },
            condition = new { @operator = "at-most", threshold = 5 },
            sustainSeconds = 120,
        });
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var listed = Assert.Single(await app.GetAlertRulesAsync());
        Assert.Equal(new AlertRuleView(rule.Id, "temperature", null, false, null!, new ConditionView("at-most", 5, null, null), 120, null, true),
            WithoutRooms(listed));
        Assert.Equal([kitchen.Id], listed.RoomIds);

        Assert.Equal(HttpStatusCode.NoContent, (await app.DisableAlertRuleAsync(rule.Id)).StatusCode);
        Assert.False(Assert.Single(await app.GetAlertRulesAsync()).Enabled);
        // Editing a disabled rule leaves it disabled.
        await app.EditAlertRuleAsync(rule.Id, new { metric = "temperature", allRooms = true, condition = new { @operator = "less-than", threshold = 10 } });
        Assert.False(Assert.Single(await app.GetAlertRulesAsync()).Enabled);
        Assert.Equal(HttpStatusCode.NoContent, (await app.EnableAlertRuleAsync(rule.Id)).StatusCode);
        Assert.True(Assert.Single(await app.GetAlertRulesAsync()).Enabled);

        Assert.Equal(HttpStatusCode.NoContent, (await app.DeleteAlertRuleAsync(rule.Id)).StatusCode);
        Assert.Empty(await app.GetAlertRulesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await app.DeleteAlertRuleAsync(rule.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.EnableAlertRuleAsync(rule.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.DisableAlertRuleAsync(rule.Id)).StatusCode);
        var greaterThan = new { @operator = "greater-than", threshold = 30 };
        Assert.Equal(HttpStatusCode.NotFound, (await app.EditAlertRuleAsync(rule.Id, new { metric = "temperature", allRooms = true, condition = greaterThan })).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_room_takes_it_out_of_the_rules_that_cover_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("temperature");
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        await app.CreateAlertRuleAsync(new
        {
            metric = "temperature",
            roomIds = new[] { kitchen.Id, office.Id },
            condition = new { @operator = "greater-than", threshold = 30 },
        });

        await app.DeleteRoomAsync(kitchen.Id);

        Assert.Equal([office.Id], Assert.Single(await app.GetAlertRulesAsync()).RoomIds);
    }

    [Fact]
    public async Task A_rule_that_does_not_make_sense_is_rejected_saying_which_field_is_wrong()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("temperature");
        await app.WaitForMetricAsync("motion");
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var above30 = new { @operator = "greater-than", threshold = 30 };
        (object Rule, string Field)[] cases =
        [
            (new { allRooms = true, condition = above30 }, "metric"),
            (new { metric = "no_such_metric", allRooms = true, condition = above30 }, "metric"),
            (new { metric = "temperature", allRooms = true }, "condition"),
            (new { metric = "temperature", allRooms = true, condition = new { @operator = "greater-than" } }, "condition"),
            (new { metric = "temperature", allRooms = true, condition = new { @operator = "outside", min = 30, max = 10 } }, "condition"),
            (new { metric = "temperature", allRooms = true, condition = new { @operator = "outside", min = 10 } }, "condition"),
            (new { metric = "temperature", allRooms = true, condition = new { @operator = "is-yes" } }, "condition"),
            (new { metric = "motion", allRooms = true, condition = above30 }, "condition"),
            (new { metric = "temperature", condition = above30 }, "roomIds"),
            (new { metric = "temperature", roomIds = Array.Empty<Guid>(), condition = above30 }, "roomIds"),
            (new { metric = "temperature", roomIds = new[] { Guid.NewGuid() }, condition = above30 }, "roomIds"),
            (new { metric = "temperature", allRooms = true, roomIds = new[] { kitchen.Id }, condition = above30 }, "roomIds"),
            (new { metric = "temperature", deviceId = device.Id, allRooms = true, condition = above30 }, "roomIds"),
            (new { metric = "temperature", deviceId = FakeDevice.NewId(), condition = above30 }, "deviceId"),
            (new { metric = "temperature", allRooms = true, condition = above30, sustainSeconds = -1 }, "sustainSeconds"),
            (new { metric = "temperature", allRooms = true, condition = above30, reminderSeconds = 0 }, "reminderSeconds"),
        ];

        foreach (var (rule, field) in cases)
        {
            var response = await app.PostAlertRuleAsync(rule);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemView>(TestContext.Current.CancellationToken);
            Assert.True(problem!.Errors.ContainsKey(field), $"{JsonSerializer.Serialize(rule)} should be rejected for {field}, not {string.Join(", ", problem.Errors.Keys)}");
        }
        Assert.Empty(await app.GetAlertRulesAsync());
    }

    [Fact]
    public async Task Every_change_to_a_rule_is_on_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.WaitForMetricAsync("temperature");
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await using var events = await app.OpenEventsAsync();
        var above30 = new { @operator = "greater-than", threshold = 30 };

        var roomRule = await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = above30 });
        Assert.Equal(roomRule.Id, (await events.WaitForAsync("alert-rule-created")).As<AlertRuleView>().Id);
        await app.DisableAlertRuleAsync(roomRule.Id);
        Assert.False((await events.WaitForAsync("alert-rule-changed")).As<AlertRuleView>().Enabled);
        // Disabling it again changes nothing, so nothing is announced.
        await app.DisableAlertRuleAsync(roomRule.Id);
        await app.EditAlertRuleAsync(roomRule.Id, new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = above30, sustainSeconds = 60 });
        await events.WaitForAsync("alert-rule-changed", e => e.As<AlertRuleView>().SustainSeconds == 60);
        Assert.Equal(2, events.Received.Count(e => e.Type == "alert-rule-changed"));

        await app.DeleteRoomAsync(kitchen.Id);
        Assert.Empty((await events.WaitForAsync("alert-rule-changed", e => e.As<AlertRuleView>().RoomIds.Count == 0)).As<AlertRuleView>().RoomIds);
        await app.DeleteAlertRuleAsync(roomRule.Id);
        Assert.Equal(roomRule.Id, (await events.WaitForAsync("alert-rule-deleted")).As<RuleIdView>().Id);

        var deviceRule = await app.CreateAlertRuleAsync(new { metric = "temperature", deviceId = device.Id, condition = above30 });
        await app.ForgetDeviceAsync(device.Id);
        await events.WaitForAsync("alert-rule-deleted", e => e.As<RuleIdView>().Id == deviceRule.Id);
    }

    // A record compares its lists by reference, so the Rooms are compared on their own.
    private static AlertRuleView WithoutRooms(AlertRuleView rule) => rule with { RoomIds = null! };

    private sealed record RuleIdView(Guid Id);

    private sealed record ValidationProblemView(Dictionary<string, string[]> Errors);
}
