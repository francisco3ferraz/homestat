using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class AlertTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Kitchen","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;
    private static readonly object Above30 = new { @operator = "greater-than", threshold = 30 };

    [Fact]
    public async Task An_alert_goes_pending_then_fires_then_resolves_as_readings_cross_the_threshold()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await app.PlaceDeviceAsync(device.Id, kitchen.Id);
        var rule = await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = Above30, sustainSeconds = 60 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var pending = (await events.WaitForAsync("alert-pending", device.Id)).As<AlertView>();
        Assert.Equal("pending", pending.Status);
        Assert.Equal(Start, pending.StartedAt);
        Assert.Null(pending.FiredAt);
        Assert.Equal(35, pending.Value.GetDouble());
        Assert.Equal((rule.Id, kitchen.Id, "temperature"), (pending.RuleId, pending.RoomId, pending.Metric));
        Assert.Equal(new ConditionView("greater-than", 30, null, null), pending.Condition);

        await app.PublishReadingsAsync(device, Start.AddSeconds(60), """{"temperature":36}""");
        var fired = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();
        Assert.Equal((pending.Id, "firing", Start.AddSeconds(60), 36.0), (fired.Id, fired.Status, fired.FiredAt, fired.Value.GetDouble()));

        // Resolving needs the condition false for the sustain duration, or a minute if that is shorter.
        await app.PublishReadingsAsync(device, Start.AddSeconds(90), """{"temperature":20}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(120), """{"temperature":21}""");
        Assert.Equal("firing", Assert.Single(await app.GetAlertsAsync()).Status);
        await app.PublishReadingsAsync(device, Start.AddSeconds(150), """{"temperature":20}""");

        var resolved = (await events.WaitForAsync("alert-resolved", device.Id)).As<AlertView>();
        Assert.Equal((pending.Id, "resolved", Start.AddSeconds(150), "cleared"), (resolved.Id, resolved.Status, resolved.ResolvedAt, resolved.ResolveReason));
        var logged = Assert.Single(await app.GetAlertsAsync());
        Assert.Equal((Start, Start.AddSeconds(60), Start.AddSeconds(150), 36.0), (logged.StartedAt, logged.FiredAt, logged.ResolvedAt, logged.Value.GetDouble()));
        Assert.Equal(["alert-pending", "alert-fired", "alert-resolved"], events.About(device.Id).Select(e => e.Type).Where(t => t.StartsWith("alert-")));
    }

    [Fact]
    public async Task A_pending_alert_whose_condition_stops_holding_is_cancelled_and_leaves_the_log()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = Above30, sustainSeconds = 60 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var pending = (await events.WaitForAsync("alert-pending", device.Id)).As<AlertView>();
        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":25}""");

        var cancelled = (await events.WaitForAsync("alert-cancelled", device.Id)).As<AlertView>();
        Assert.Equal(pending.Id, cancelled.Id);
        Assert.Empty(await app.GetAlertsAsync());
    }

    [Fact]
    public async Task A_firing_alert_is_returned_by_id_as_the_log_shows_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        var rule = await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var fired = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        var alert = await app.GetAlertAsync(fired.Id);

        Assert.NotNull(alert);
        Assert.Equal((fired.Id, rule.Id, device.Id, kitchen.Id, "temperature", "firing"), (alert.Id, alert.RuleId, alert.DeviceId, alert.RoomId, alert.Metric, alert.Status));
        Assert.Equal(new ConditionView("greater-than", 30, null, null), alert.Condition);
        Assert.Equal((35.0, Start, (DateTimeOffset?)Start, (DateTimeOffset?)null, (string?)null),
            (alert.Value.GetDouble(), alert.StartedAt, alert.FiredAt, alert.ResolvedAt, alert.ResolveReason));
    }

    [Fact]
    public async Task A_resolved_alert_older_than_the_log_lists_is_still_returned_by_id()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        var rules = new List<AlertRuleView>();
        for (var i = 0; i < 201; i++)
            rules.Add(await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = Above30 }));
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var firing = await Eventually.Get(async () => await app.GetAlertsAsync() is { Count: 201 } log ? log : null, "201 firing alerts");
        var oldest = firing.Single(a => a.RuleId == rules[0].Id);

        // Resolved before the other 200, so they push it out of the log.
        await app.DeleteAlertRuleAsync(rules[0].Id);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        await app.DeleteRoomAsync(kitchen.Id);
        var log = await Eventually.Get(async () => await app.GetAlertsAsync() is var l && l.All(a => a.Status == "resolved") ? l : null, "every alert resolved");

        Assert.Equal(200, log.Count);
        Assert.DoesNotContain(log, a => a.Id == oldest.Id);
        var alert = await app.GetAlertAsync(oldest.Id);
        Assert.Equal((oldest.Id, "resolved", "rule-deleted", (DateTimeOffset?)Start), (alert!.Id, alert.Status, alert.ResolveReason, alert.FiredAt));
    }

    [Fact]
    public async Task An_unknown_alert_and_a_cancelled_pending_one_are_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { kitchen.Id }, condition = Above30, sustainSeconds = 60 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var pending = (await events.WaitForAsync("alert-pending", device.Id)).As<AlertView>();
        Assert.Equal("pending", (await app.GetAlertAsync(pending.Id))!.Status);

        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":25}""");
        await events.WaitForAsync("alert-cancelled", device.Id);

        Assert.Null(await app.GetAlertAsync(pending.Id));
        Assert.Null(await app.GetAlertAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_device_rule_replaces_the_room_rule_on_its_metric_and_ends_its_alert()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        var roomRule = await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await events.WaitForAsync("alert-fired", device.Id);

        var deviceRule = await app.CreateAlertRuleAsync(new
        {
            metric = "temperature",
            deviceId = device.Id,
            condition = new { @operator = "greater-than", threshold = 40 },
        });

        var ended = (await events.WaitForAsync("alert-resolved", device.Id)).As<AlertView>();
        Assert.Equal((roomRule.Id, "no-longer-applies"), (ended.RuleId, ended.ResolveReason));
        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":38}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(60), """{"temperature":45}""");
        var fired = (await events.WaitForAsync("alert-fired", device.Id, e => e.As<AlertView>().RuleId == deviceRule.Id)).As<AlertView>();
        Assert.Equal((kitchen.Id, 45.0), (fired.RoomId, fired.Value.GetDouble()));
        Assert.Equal(2, events.About(device.Id).Count(e => e.Type == "alert-fired"));
    }

    [Fact]
    public async Task Moving_a_device_to_another_room_force_resolves_its_firing_alert()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        var office = await app.CreateRoomAsync("Office");
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await events.WaitForAsync("alert-fired", device.Id);

        // Placing it in the Room it is already in moves nothing.
        await app.PlaceDeviceAsync(device.Id, kitchen.Id);
        Assert.Equal("firing", Assert.Single(await app.GetAlertsAsync()).Status);
        app.Clock.SetUtcNow(Start.AddMinutes(5));
        await app.PlaceDeviceAsync(device.Id, office.Id);

        var resolved = (await events.WaitForAsync("alert-resolved", device.Id)).As<AlertView>();
        Assert.Equal((kitchen.Id, Start.AddMinutes(5), "device-moved"), (resolved.RoomId, resolved.ResolvedAt, resolved.ResolveReason));
        // The next Reading starts a new Alert in front of the new Room.
        await app.PublishReadingsAsync(device, Start.AddMinutes(6), """{"temperature":35}""");
        var again = (await events.WaitForAsync("alert-fired", device.Id, e => e.As<AlertView>().Id != resolved.Id)).As<AlertView>();
        Assert.Equal(office.Id, again.RoomId);
    }

    [Fact]
    public async Task Editing_disabling_or_deleting_a_rule_force_resolves_its_firing_alert()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        var rule = await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        var minute = 0;

        async Task<AlertView> FireAndThen(Func<Task<HttpResponseMessage>> change)
        {
            var at = Start.AddMinutes(++minute);
            await app.PublishReadingsAsync(device, at, """{"temperature":35}""");
            var fired = await events.WaitForAsync("alert-fired", device.Id, e => e.As<AlertView>().StartedAt == at);
            Assert.True((await change()).IsSuccessStatusCode);
            return (await events.WaitForAsync("alert-resolved", device.Id, e => e.As<AlertView>().Id == fired.As<AlertView>().Id)).As<AlertView>();
        }

        var edited = await FireAndThen(() => app.EditAlertRuleAsync(rule.Id, new { metric = "temperature", allRooms = true, condition = Above30, sustainSeconds = 0 }));
        Assert.Equal("rule-edited", edited.ResolveReason);
        var disabled = await FireAndThen(() => app.DisableAlertRuleAsync(rule.Id));
        Assert.Equal("rule-disabled", disabled.ResolveReason);

        // A disabled rule raises nothing.
        await app.PublishReadingsAsync(device, Start.AddMinutes(10), """{"temperature":35}""");
        Assert.Equal(2, (await app.GetAlertsAsync()).Count);
        await app.EnableAlertRuleAsync(rule.Id);
        minute = 10;
        var deleted = await FireAndThen(() => app.DeleteAlertRuleAsync(rule.Id));
        Assert.Equal("rule-deleted", deleted.ResolveReason);

        Assert.Equal(["rule-deleted", "rule-disabled", "rule-edited"], (await app.GetAlertsAsync()).Select(a => a.ResolveReason));
    }

    [Fact]
    public async Task Forgetting_a_device_force_resolves_its_alerts_and_deletes_its_device_rules()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var rule = await app.CreateAlertRuleAsync(new { metric = "temperature", deviceId = device.Id, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await events.WaitForAsync("alert-fired", device.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await app.ForgetDeviceAsync(device.Id)).StatusCode);

        var resolved = (await events.WaitForAsync("alert-resolved", device.Id)).As<AlertView>();
        Assert.Equal((rule.Id, "device-forgotten"), (resolved.RuleId, resolved.ResolveReason));
        Assert.Empty(await app.GetAlertRulesAsync());
    }

    [Fact]
    public async Task Deleting_a_devices_room_force_resolves_its_firing_alert()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (device, kitchen) = await PlacedDeviceAsync(app);
        await using var _ = device;
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await events.WaitForAsync("alert-fired", device.Id);

        await app.DeleteRoomAsync(kitchen.Id);

        Assert.Equal("device-moved", (await events.WaitForAsync("alert-resolved", device.Id)).As<AlertView>().ResolveReason);
    }

    [Fact]
    public async Task An_unassigned_device_fires_only_its_device_rules_and_its_alerts_have_no_room()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        Assert.Empty(await app.GetAlertsAsync());
        var deviceRule = await app.CreateAlertRuleAsync(new { metric = "temperature", deviceId = device.Id, condition = Above30 });
        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":35}""");

        var fired = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();
        Assert.Equal((deviceRule.Id, (Guid?)null), (fired.RuleId, fired.RoomId));
        Assert.Single(await app.GetAlertsAsync());
    }

    [Fact]
    public async Task Readings_held_by_a_metric_conflict_raise_no_alert()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        // Its own Metric key: every backend under test hears the retained announces of tests running alongside it.
        var key = "m_" + FakeDevice.NewId();
        await using var first = await app.AnnouncedDeviceAsync(TwoMetrics(key, "°C"));
        await using var device = await app.AnnouncedDeviceAsync(TwoMetrics(key, "°F"));
        await app.WaitForConflictAsync(device.Id, key);
        await app.CreateAlertRuleAsync(new { metric = key, deviceId = device.Id, condition = Above30 });

        // Humidity isn't held, so the helper sees this message stored.
        await app.PublishReadingsAsync(device, Start, $$"""{"{{key}}":95,"humidity":40}""");

        Assert.Empty(await app.GetAlertsAsync());
    }

    private static async Task<(FakeDevice Device, RoomView Room)> PlacedDeviceAsync(HomestatApp app)
    {
        var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        await app.PlaceDeviceAsync(device.Id, kitchen.Id);
        return (device, kitchen);
    }

    private static string TwoMetrics(string key, string unit) => $$"""
        {"name":"Hall","sensors":[{"key":"dht11","metrics":[
          {"key":"{{key}}","name":"Temperature","unit":"{{unit}}","kind":"numeric","interval":30},
          {"key":"humidity","name":"Humidity","unit":"%","kind":"numeric","interval":30}]}]}
        """;
}
