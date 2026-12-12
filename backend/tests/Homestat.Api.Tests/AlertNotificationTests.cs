using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class AlertNotificationTests(Infrastructure infra)
{
    private const string Thermometer = """
        {"name":"Bedside","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;
    private static readonly object Above30 = new { @operator = "greater-than", threshold = 30 };

    [Fact]
    public async Task An_alert_in_the_parents_room_notifies_both_parents_when_it_fires_and_when_it_resolves()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.PlaceDeviceAsync(device.Id, family.Parents.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", roomIds = new[] { family.Parents.Id }, condition = Above30 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        var fired = await app.GetNotificationsAsync($"?alertId={alert.Id}");
        Assert.Equal(["Dad", "Mum"], fired.Select(n => n.PersonName).Order());
        Assert.All(fired, n => Assert.Equal(("alert-fired", alert.Id), (n.Subject, n.AlertId)));
        Assert.All(fired, n => Assert.Equal("Homestat alert in Parents' room: Temperature on Bedside is 35 °C (rule: above 30 °C).", n.Text));
        // The second send waits out the Notifier's spacing.
        app.Clock.SetUtcNow(Start.AddSeconds(10));
        await Eventually.Get(() => Task.FromResult(app.Notifier.Delivered.Count == 2 ? app.Notifier.Delivered : null), "both parents told");
        Assert.Equal(["+34600000001", "+34600000002"], app.Notifier.Delivered.Select(d => d.Phone).Order());

        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":20}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(90), """{"temperature":21}""");
        await events.WaitForAsync("alert-resolved", device.Id);

        var resolved = (await app.GetNotificationsAsync($"?alertId={alert.Id}")).Where(n => n.Subject == "alert-resolved").ToList();
        Assert.Equal(["Dad", "Mum"], resolved.Select(n => n.PersonName).Order());
        Assert.All(resolved, n => Assert.Equal("Homestat resolved in Parents' room: Temperature on Bedside is no longer above 30 °C (now 21 °C).", n.Text));
    }

    [Fact]
    public async Task An_alert_in_my_sisters_room_notifies_all_three_of_us()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.PlaceDeviceAsync(device.Id, family.Sister.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        Assert.Equal(["Dad", "Me", "Mum"], (await app.GetNotificationsAsync($"?alertId={alert.Id}")).Select(n => n.PersonName).Order());
    }

    [Fact]
    public async Task Changing_subscriptions_mid_alert_does_not_change_who_hears_it_resolve()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.PlaceDeviceAsync(device.Id, family.Mine.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        // I stop hearing about my room and Dad starts.
        await app.EditPersonAsync(family.Me.Id, new { name = "Me", phone = "+34600000003", roomIds = new[] { family.Sister.Id } });
        await app.EditPersonAsync(family.Dad.Id, new { name = "Dad", phone = "+34600000002", roomIds = new[] { family.Parents.Id, family.Mine.Id } });
        await app.PublishReadingsAsync(device, Start.AddSeconds(30), """{"temperature":20}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(90), """{"temperature":20}""");
        await events.WaitForAsync("alert-resolved", device.Id);

        var told = await app.GetNotificationsAsync($"?alertId={alert.Id}");
        Assert.Equal([("Me", "alert-resolved"), ("Me", "alert-fired")], told.Select(n => (n.PersonName, n.Subject)));
    }

    [Fact]
    public async Task Moving_a_device_ends_its_alert_and_tells_the_people_told_it_started()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.PlaceDeviceAsync(device.Id, family.Parents.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        await app.PlaceDeviceAsync(device.Id, family.Sister.Id);
        await events.WaitForAsync("alert-resolved", device.Id);

        var ended = (await app.GetNotificationsAsync($"?alertId={alert.Id}")).Where(n => n.Subject == "alert-resolved").ToList();
        Assert.Equal(["Dad", "Mum"], ended.Select(n => n.PersonName).Order());
        Assert.All(ended, n => Assert.Equal(
            "Homestat alert ended in Parents' room: Temperature on Bedside (rule: above 30 °C). The Device was moved out of the Room.", n.Text));
    }

    [Fact]
    public async Task A_yes_no_metric_that_stays_yes_notifies_once()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync("""
            {"name":"Hall","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":5}]}]}
            """);
        await app.PlaceDeviceAsync(device.Id, family.Mine.Id);
        await app.CreateAlertRuleAsync(new { metric = "motion", roomIds = new[] { family.Mine.Id }, condition = new { @operator = "is-yes" } });
        await using var events = await app.OpenEventsAsync();

        foreach (var seconds in new[] { 0, 5, 10, 15, 20 })
            await app.PublishReadingsAsync(device, Start.AddSeconds(seconds), """{"motion":true}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        var told = Assert.Single(await app.GetNotificationsAsync());
        Assert.Equal(("Me", alert.Id, "Homestat alert in My room: Motion on Hall is yes (rule: is yes)."), (told.PersonName, told.AlertId, told.Text));
    }

    [Fact]
    public async Task An_alert_on_an_unassigned_device_notifies_nobody()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.CreateAlertRuleAsync(new { metric = "temperature", deviceId = device.Id, condition = Above30, reminderSeconds = 60 });
        await using var events = await app.OpenEventsAsync();

        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await events.WaitForAsync("alert-fired", device.Id);
        await app.PublishReadingsAsync(device, Start.AddSeconds(60), """{"temperature":36}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(90), """{"temperature":20}""");
        await app.PublishReadingsAsync(device, Start.AddSeconds(150), """{"temperature":20}""");
        await events.WaitForAsync("alert-resolved", device.Id);

        Assert.Empty(await app.GetNotificationsAsync());
    }

    [Fact]
    public async Task A_firing_alert_reminds_the_people_told_it_started_on_its_rules_interval()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var family = await FamilyAsync(app);
        await using var device = await app.AnnouncedDeviceAsync(Thermometer);
        await app.PlaceDeviceAsync(device.Id, family.Parents.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", allRooms = true, condition = Above30, reminderSeconds = 600 });
        await using var events = await app.OpenEventsAsync();
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        var alert = (await events.WaitForAsync("alert-fired", device.Id)).As<AlertView>();

        app.Clock.SetUtcNow(Start.AddMinutes(10));

        await events.WaitForAsync("notification-queued", e => e.As<NotificationView>().Subject == "alert-reminder");
        var reminders = await Eventually.Get(async () =>
        {
            var queued = (await app.GetNotificationsAsync($"?alertId={alert.Id}")).Where(n => n.Subject == "alert-reminder").ToList();
            return queued.Count == 2 ? queued : null;
        }, "a reminder to both parents");
        Assert.All(reminders, n => Assert.Equal("Homestat reminder in Parents' room: Temperature on Bedside is still above 30 °C, for 10 min now.", n.Text));
    }

    private sealed record Family(RoomView Parents, RoomView Mine, RoomView Sister, PersonView Mum, PersonView Dad, PersonView Me);

    // Mum and Dad hear about their room, I hear about mine, and all three of us hear about my sister's.
    private static async Task<Family> FamilyAsync(HomestatApp app)
    {
        var parents = await app.CreateRoomAsync("Parents' room");
        var mine = await app.CreateRoomAsync("My room");
        var sister = await app.CreateRoomAsync("Sister's room");
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { parents.Id, sister.Id } });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34600000002", apiKey = "2222222", roomIds = new[] { parents.Id, sister.Id } });
        var me = await app.CreatePersonAsync(new { name = "Me", phone = "+34600000003", apiKey = "3333333", roomIds = new[] { mine.Id, sister.Id } });
        return new Family(parents, mine, sister, mum, dad, me);
    }
}
