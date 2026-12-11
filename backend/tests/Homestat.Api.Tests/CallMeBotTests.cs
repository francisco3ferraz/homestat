using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

// The real CallMeBot adapter against a stand-in CallMeBot. CallMeBot doesn't document its answers; these are the ones
// integrations report, and it can answer 200 to a send it refused.
public sealed class CallMeBotTests(Infrastructure infra)
{
    [Theory]
    [InlineData(200, "Message queued. You will receive it in a few seconds.", "sent", null)]
    [InlineData(203, "<p><b>Message queued</b></p><p>You will receive it in a few seconds.</p>", "sent", null)]
    [InlineData(200, "<p>Message Sent to +34612345678</p>", "sent", null)]
    [InlineData(200, "<p><b>APIKey is invalid.</b> You need to get a new API key.</p>", "failed", "CallMeBot answered 200: APIKey is invalid. You need to get a new API key.")]
    [InlineData(200, "Not allowed. Phone number not activated.", "failed", "CallMeBot answered 200: Not allowed. Phone number not activated.")]
    [InlineData(200, "<html><body>Something we have never seen</body></html>", "failed", "CallMeBot answered 200: Something we have never seen")]
    [InlineData(400, "Bad request", "failed", "CallMeBot answered 400: Bad request")]
    [InlineData(503, "Service Unavailable", "retrying", "CallMeBot answered 503: Service Unavailable")]
    [InlineData(429, "", "retrying", "CallMeBot answered 429.")]
    public async Task A_send_counts_as_sent_only_when_callmebot_says_it_queued_it(int status, string body, string expected, string? lastError)
    {
        await using var callMeBot = await FakeCallMeBot.StartAsync();
        await using var app = await HomestatApp.StartAsync(infra, callMeBot);
        var mum = await app.CreatePersonAsync(new { name = "Mum", phone = "+34612345678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();
        callMeBot.Answer((status, body));

        await app.SendTestNotificationAsync(mum.Id);

        var tried = (await events.WaitForAsync("notification-changed")).As<NotificationView>();
        Assert.Equal((expected, 1, lastError), (tried.Status, tried.Attempts, tried.LastError));
    }

    [Fact]
    public async Task Callmebot_gets_the_number_key_and_text_as_they_are()
    {
        await using var callMeBot = await FakeCallMeBot.StartAsync();
        await using var app = await HomestatApp.StartAsync(infra, callMeBot);
        var mum = await app.CreatePersonAsync(new { name = "Mãe & co", phone = "+351 912 345 678", apiKey = "9081726" });
        await using var events = await app.OpenEventsAsync();

        await app.SendTestNotificationAsync(mum.Id);

        await events.WaitForAsync("notification-changed", e => e.As<NotificationView>().Status == "sent");
        var request = Assert.Single(callMeBot.Requests);
        Assert.Equal(("+351912345678", "9081726"), (request.Phone, request.ApiKey));
        Assert.Equal("Homestat test: Mãe & co, you're set up to get notifications from Homestat on WhatsApp.", request.Text);
    }
}
