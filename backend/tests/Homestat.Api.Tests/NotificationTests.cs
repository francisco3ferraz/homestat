using System.Net;
using System.Net.Http.Json;
using Homestat.Api.Notifications;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class NotificationTests(Infrastructure infra)
{
    private static readonly DateTimeOffset Start = HomestatApp.Start;

    [Fact]
    public async Task A_test_notification_is_queued_then_delivered_to_the_person()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();

        var response = await app.SendTestNotificationAsync(mum.Id);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var queued = (await response.Content.ReadFromJsonAsync<NotificationView>(TestContext.Current.CancellationToken))!;
        Assert.Equal((mum.Id, "Mum", "test", "queued", 0, Start), (queued.PersonId, queued.PersonName, queued.Subject, queued.Status, queued.Attempts, queued.QueuedAt));
        Assert.Equal(queued.Id, (await events.WaitForAsync("notification-queued")).As<NotificationView>().Id);
        var sent = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "sent")).As<NotificationView>();
        Assert.Equal((queued.Id, 1, Start, (string?)null), (sent.Id, sent.Attempts, sent.SentAt, sent.LastError));
        var delivered = Assert.Single(app.Notifier.Delivered);
        Assert.Equal(("+34612345678", "9081726"), (delivered.Phone, delivered.ApiKey));
        Assert.Contains("Mum", delivered.Text);
        Assert.Equal(delivered.Text, queued.Text);
        Assert.Equal("sent", Assert.Single(await app.GetNotificationsAsync()).Status);
    }

    [Fact]
    public async Task A_send_that_fails_for_now_is_retried_after_a_backoff_and_then_delivered()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();
        app.Notifier.Script(SendResult.Transient("CallMeBot answered 503"));

        await app.SendTestNotificationAsync(mum.Id);

        var retrying = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "retrying")).As<NotificationView>();
        Assert.Equal((1, "CallMeBot answered 503", Start.AddSeconds(30)), (retrying.Attempts, retrying.LastError, retrying.NextAttemptAt));
        Assert.Empty(app.Notifier.Delivered);
        app.Clock.SetUtcNow(Start.AddSeconds(30));
        var sent = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "sent")).As<NotificationView>();
        Assert.Equal((2, Start.AddSeconds(30)), (sent.Attempts, sent.SentAt));
        Assert.Single(app.Notifier.Delivered);
    }

    [Fact]
    public async Task A_send_that_can_never_work_is_marked_failed_at_once()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();
        app.Notifier.Script(SendResult.Permanent("The API key is invalid"));

        await app.SendTestNotificationAsync(mum.Id);

        var failed = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "failed")).As<NotificationView>();
        Assert.Equal((1, "The API key is invalid", (DateTimeOffset?)null), (failed.Attempts, failed.LastError, failed.NextAttemptAt));
        Assert.Equal("failed", Assert.Single(await app.GetNotificationsAsync("?status=failed")).Status);
    }

    [Fact]
    public async Task A_send_that_keeps_failing_is_retried_with_doubling_backoff_then_marked_failed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();
        app.Notifier.Script([.. Enumerable.Repeat(SendResult.Transient("CallMeBot timed out"), 6)]);

        await app.SendTestNotificationAsync(mum.Id);

        // Retries come 30 s, 1, 2, 4 and 8 minutes apart.
        int[] attemptsAtSeconds = [30, 90, 210, 450, 930];
        foreach (var (seconds, attempt) in attemptsAtSeconds.Select((s, i) => (s, i + 1)))
        {
            var retrying = await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Attempts == attempt);
            Assert.Equal(("retrying", Start.AddSeconds(seconds)), (retrying.As<NotificationView>().Status, retrying.As<NotificationView>().NextAttemptAt));
            app.Clock.SetUtcNow(Start.AddSeconds(seconds));
        }
        var failed = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Attempts == 6)).As<NotificationView>();
        Assert.Equal(("failed", "CallMeBot timed out"), (failed.Status, failed.LastError));
        Assert.Equal(6, app.Notifier.Attempts);
    }

    [Fact]
    public async Task Sends_are_spaced_out_so_callmebot_does_not_refuse_them()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34612345679", apiKey = "9081727" });
        await using var events = await app.OpenEventsAsync();

        await app.SendTestNotificationAsync(mum.Id);
        await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().PersonId == mum.Id);
        await app.SendTestNotificationAsync(dad.Id);
        await events.WaitForAsync("notification-queued", e => e.As<NotificationView>().PersonId == dad.Id);

        // The fake asks for 10 s between sends.
        app.Clock.SetUtcNow(Start.AddSeconds(9));
        Assert.Equal("queued", (await app.GetNotificationsAsync($"?personId={dad.Id}")).Single().Status);
        app.Clock.SetUtcNow(Start.AddSeconds(10));
        var sent = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().PersonId == dad.Id)).As<NotificationView>();
        Assert.Equal(("sent", Start.AddSeconds(10)), (sent.Status, sent.SentAt));
    }

    [Fact]
    public async Task The_log_lists_the_newest_first_and_filters_by_person_and_status()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34612345679", apiKey = "9081727" });
        await using var events = await app.OpenEventsAsync();
        app.Notifier.Script(SendResult.Permanent("The API key is invalid"));
        await app.SendTestNotificationAsync(mum.Id);
        await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "failed");
        app.Clock.SetUtcNow(Start.AddMinutes(1));
        await app.SendTestNotificationAsync(dad.Id);
        await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "sent");

        Assert.Equal(["Dad", "Mum"], (await app.GetNotificationsAsync()).Select(n => n.PersonName));
        Assert.Equal(["Mum"], (await app.GetNotificationsAsync($"?personId={mum.Id}")).Select(n => n.PersonName));
        Assert.Equal(["Dad"], (await app.GetNotificationsAsync("?status=sent")).Select(n => n.PersonName));
        Assert.Empty(await app.GetNotificationsAsync($"?personId={dad.Id}&status=failed"));
    }

    [Fact]
    public async Task A_notification_for_a_person_deleted_before_it_was_sent_fails_and_stays_in_the_log()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        var dad = await app.CreatePersonAsync(new { name = "Dad", phone = "+34612345679", apiKey = "9081727" });
        await using var events = await app.OpenEventsAsync();
        await app.SendTestNotificationAsync(mum.Id);
        await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "sent");
        // Spacing holds Dad's back until the clock moves.
        await app.SendTestNotificationAsync(dad.Id);

        await app.DeletePersonAsync(dad.Id);
        app.Clock.SetUtcNow(Start.AddSeconds(10));

        var failed = (await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "failed")).As<NotificationView>();
        Assert.Equal(("Dad", (Guid?)null, 0), (failed.PersonName, failed.PersonId, failed.Attempts));
        Assert.Single(app.Notifier.Delivered);
    }

    [Fact]
    public async Task A_test_notification_for_an_unknown_person_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        Assert.Equal(HttpStatusCode.NotFound, (await app.SendTestNotificationAsync(Guid.NewGuid())).StatusCode);
    }
}
