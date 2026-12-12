using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class OfflineDeviceTests(Infrastructure infra)
{
    private const string Thermometer = """
        {"name":"Bedside","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;

    [Fact]
    public async Task Only_admins_hear_when_a_device_has_been_offline_for_five_minutes_and_again_when_it_comes_back()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var household = await HouseholdAsync(app);
        await using var device = await OnlineDeviceAsync(app, household.Room.Id);
        await using var events = await app.OpenEventsAsync();

        device.Drop();
        await events.WaitForAsync("device-offline", device.Id);
        app.Clock.SetUtcNow(Start.AddMinutes(5));

        var offline = await AdminNotificationsAsync(app, device.Id, 1);
        Assert.Equal([("Me", household.Admin.Id, "device-offline", "Homestat: Bedside in Parents' room has been offline for 5 min.")],
            offline.Select(n => (n.PersonName, n.PersonId!.Value, n.Subject, n.Text)));
        Assert.Null(offline[0].AlertId);

        app.Clock.SetUtcNow(Start.AddMinutes(12));
        await device.StatusAsync("online");

        var told = await AdminNotificationsAsync(app, device.Id, 2);
        Assert.Equal([("Me", "device-online", "Homestat: Bedside in Parents' room is back online after 12 min offline."), ("Me", "device-offline", offline[0].Text)],
            told.Select(n => (n.PersonName, n.Subject, n.Text)));
    }

    [Fact]
    public async Task A_device_that_goes_quiet_is_reported_five_minutes_after_it_is_marked_offline()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await HouseholdAsync(app);
        await using var device = await OnlineDeviceAsync(app, roomId: null);
        await app.PublishReadingsAsync(device, Start.AddMinutes(1), """{"temperature":21}""");

        app.Clock.SetUtcNow(Start.AddMinutes(3));
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        app.Clock.SetUtcNow(Start.AddMinutes(7));
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);

        app.Clock.SetUtcNow(Start.AddMinutes(8));
        var offlineFor5 = Assert.Single(await AdminNotificationsAsync(app, device.Id, 1));
        Assert.Equal("Homestat: the Unassigned Device Bedside has been offline for 5 min.", offlineFor5.Text);
    }

    [Fact]
    public async Task A_restart_does_not_take_the_brokers_old_online_status_for_the_device_coming_back()
    {
        var app = await HomestatApp.StartAsync(infra);
        await HouseholdAsync(app);
        await using var device = await OnlineDeviceAsync(app, roomId: null);
        app.Clock.SetUtcNow(Start.AddMinutes(3));
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        app.Clock.SetUtcNow(Start.AddMinutes(8));
        await AdminNotificationsAsync(app, device.Id, 1);

        // The broker still holds the "online" the Device published, and replays it to the new backend. It replays
        // retained topics in the order they first appeared, so once a Device that first connected while the backend
        // was down shows online, the replay of this one has been handled.
        var sentinel = app.Device();
        await using var restarted = await app.RestartAsync(async () =>
        {
            await sentinel.AnnounceAsync(Thermometer);
            await sentinel.StatusAsync("online");
        });
        await using var _ = sentinel;
        await restarted.WaitForDeviceAsync(sentinel.Id, d => d.Online);
        Assert.False((await restarted.GetDeviceAsync(device.Id))!.Online);
        restarted.Clock.SetUtcNow(Start.AddMinutes(20));
        await device.ReadingsAsync(Start.AddMinutes(20), """{"temperature":21}""");

        var told = await AdminNotificationsAsync(restarted, device.Id, 2);
        Assert.Equal("Homestat: the Unassigned Device Bedside is back online after 17 min offline.", told[0].Text);
        Assert.Single(told, n => n.Subject == "device-online");
    }

    [Fact]
    public async Task A_device_back_within_five_minutes_tells_nobody()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var household = await HouseholdAsync(app);
        await using var blip = await OnlineDeviceAsync(app, household.Room.Id);
        await using var dead = await OnlineDeviceAsync(app, household.Room.Id);

        blip.Drop();
        dead.Drop();
        await app.WaitForDeviceAsync(blip.Id, d => !d.Online);
        app.Clock.SetUtcNow(Start.AddMinutes(4));
        await blip.StatusAsync("online");
        await app.WaitForDeviceAsync(blip.Id, d => d.Online);
        app.Clock.SetUtcNow(Start.AddMinutes(10));

        await AdminNotificationsAsync(app, dead.Id, 1);
        Assert.Empty(await app.GetNotificationsAsync($"?deviceId={blip.Id}"));
    }

    [Fact]
    public async Task A_firing_alert_keeps_firing_while_its_device_is_offline()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var household = await HouseholdAsync(app);
        await using var device = await OnlineDeviceAsync(app, household.Room.Id);
        await app.CreateAlertRuleAsync(new { metric = "temperature", deviceId = device.Id, condition = new { @operator = "greater-than", threshold = 30 } });
        await app.PublishReadingsAsync(device, Start, """{"temperature":35}""");
        await Eventually.Get(async () => (await app.GetAlertsAsync()).SingleOrDefault(a => a.DeviceId == device.Id && a.Status == "firing"), "a firing alert");

        device.Drop();
        await app.WaitForDeviceAsync(device.Id, d => !d.Online);
        app.Clock.SetUtcNow(Start.AddHours(1));
        await AdminNotificationsAsync(app, device.Id, 1);

        var alert = Assert.Single(await app.GetAlertsAsync(), a => a.DeviceId == device.Id);
        Assert.Equal(("firing", (DateTimeOffset?)null), (alert.Status, alert.ResolvedAt));
    }

    /// <param name="roomId">Null to leave it an Unassigned Device.</param>
    private static async Task<FakeDevice> OnlineDeviceAsync(HomestatApp app, Guid? roomId)
    {
        var device = await app.AnnouncedDeviceAsync(Thermometer);
        await device.StatusAsync("online");
        await app.WaitForDeviceAsync(device.Id, d => d.Online);
        if (roomId is { } room)
            (await app.PlaceDeviceAsync(device.Id, room)).EnsureSuccessStatusCode();
        return device;
    }

    /// <summary>
    /// Waits for at least <paramref name="count"/> Notifications telling the Admins the Device went offline or came
    /// back, and returns them newest first.
    /// </summary>
    private static Task<List<NotificationView>> AdminNotificationsAsync(HomestatApp app, string deviceId, int count) =>
        Eventually.Get(async () =>
        {
            // Every backend under test shares one broker, so other tests' Devices go offline here too.
            var found = await app.GetNotificationsAsync($"?deviceId={deviceId}");
            return found.Count >= count ? found : null;
        }, $"{count} Notifications about device {deviceId}");

    // Mum is subscribed to the Device's Room; only I am an Admin.
    private static async Task<Household> HouseholdAsync(HomestatApp app)
    {
        var room = await app.CreateRoomAsync("Parents' room");
        await app.CreatePersonAsync(new { name = "Mum", phone = "+34600000001", apiKey = "1111111", roomIds = new[] { room.Id } });
        var admin = await app.CreatePersonAsync(new { name = "Me", phone = "+34600000003", apiKey = "3333333", isAdmin = true });
        return new Household(room, admin);
    }

    private sealed record Household(RoomView Room, PersonView Admin);
}
