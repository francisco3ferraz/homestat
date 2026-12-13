using Homestat.Api.Notifications;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class SystemStatusTests(Infrastructure infra)
{
    private static readonly DateTimeOffset Start = HomestatApp.Start;

    [Fact]
    public async Task Status_reports_the_broker_and_database_connected_with_the_version_and_start_time()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var status = await app.GetStatusAsync();

        Assert.True(status.Broker.Connected);
        Assert.True(status.Database.Connected);
        Assert.False(string.IsNullOrWhiteSpace(status.Backend.Version));
        Assert.Equal(Start, status.Backend.StartedAt);
        Assert.Equal(new NotificationQueueView(0, 0, 0, null), status.Notifications);
    }

    [Fact]
    public async Task The_queue_counts_and_last_delivery_follow_notifications_each_change_with_an_event()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();
        app.Notifier.Script(SendResult.Transient("CallMeBot answered 503"), SendResult.Permanent("The API key is invalid"));

        await app.SendTestNotificationAsync(mum.Id);
        await events.WaitForAsync("system-status-changed", e => e.As<SystemStatusView>().Notifications == new NotificationQueueView(0, 1, 0, null));
        Assert.Equal(new NotificationQueueView(0, 1, 0, null), (await app.GetStatusAsync()).Notifications);

        // The retry, 30 s on, fails for good.
        app.Clock.SetUtcNow(Start.AddSeconds(30));
        await events.WaitForAsync("system-status-changed", e => e.As<SystemStatusView>().Notifications == new NotificationQueueView(0, 0, 1, null));
        Assert.Equal(new NotificationQueueView(0, 0, 1, null), (await app.GetStatusAsync()).Notifications);

        // The fake asks for 10 s between sends.
        app.Clock.SetUtcNow(Start.AddSeconds(40));
        await app.SendTestNotificationAsync(mum.Id);
        var delivered = new NotificationQueueView(0, 0, 1, Start.AddSeconds(40));
        await events.WaitForAsync("system-status-changed", e => e.As<SystemStatusView>().Notifications == delivered);
        Assert.Equal(delivered, (await app.GetStatusAsync()).Notifications);

        // A day after it failed, the failure no longer counts.
        app.Clock.SetUtcNow(Start.AddSeconds(30).AddHours(24).AddSeconds(5));
        var aged = new NotificationQueueView(0, 0, 0, Start.AddSeconds(40));
        await events.WaitForAsync("system-status-changed", e => e.As<SystemStatusView>().Notifications == aged);
        Assert.Equal(aged, (await app.GetStatusAsync()).Notifications);

        var changes = events.Received.Where(e => e.Type == "system-status-changed").Select(e => e.As<SystemStatusView>()).ToList();
        Assert.All(changes.Zip(changes.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Fact]
    public async Task Losing_the_broker_shows_disconnected_and_getting_it_back_shows_connected_each_with_an_event()
    {
        await using var own = await infra.WithOwnBrokerAsync();
        await using var app = await HomestatApp.StartAsync(own);
        await using var events = await app.OpenEventsAsync();

        app.Clock.SetUtcNow(Start.AddMinutes(1));
        await own.StopBrokerAsync();
        var lost = (await events.WaitForAsync("system-status-changed", e => !e.As<SystemStatusView>().Broker.Connected)).As<SystemStatusView>();
        Assert.Equal(new BrokerView(false, Start.AddMinutes(1)), lost.Broker);
        Assert.Equal(lost.Broker, (await app.GetStatusAsync()).Broker);

        app.Clock.SetUtcNow(Start.AddMinutes(2));
        await own.StartBrokerAsync();
        var back = (await events.WaitForAsync("system-status-changed", e => e.As<SystemStatusView>().Broker.Connected)).As<SystemStatusView>();
        Assert.Equal(new BrokerView(true, Start.AddMinutes(2)), back.Broker);
        Assert.Equal(back.Broker, (await app.GetStatusAsync()).Broker);
    }
}
