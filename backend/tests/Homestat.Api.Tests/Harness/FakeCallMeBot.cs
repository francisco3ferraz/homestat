using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Homestat.Api.Tests.Harness;

public sealed record CallMeBotRequest(string? Phone, string? ApiKey, string? Text);

// A stand-in for api.callmebot.com, so a test can run the real CallMeBot adapter against the answers CallMeBot gives.
public sealed class FakeCallMeBot : IAsyncDisposable
{
    private readonly WebApplication _server;
    private readonly ConcurrentQueue<(int Status, string Body)> _answers = new();
    private readonly ConcurrentQueue<CallMeBotRequest> _requests = new();

    private FakeCallMeBot(WebApplication server) => _server = server;

    public string Url { get; private set; } = null!;

    public IReadOnlyCollection<CallMeBotRequest> Requests => _requests;

    public static async Task<FakeCallMeBot> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var fake = new FakeCallMeBot(builder.Build());
        fake._server.MapGet("/whatsapp.php", (HttpRequest request) =>
        {
            fake._requests.Enqueue(new CallMeBotRequest(request.Query["phone"], request.Query["apikey"], request.Query["text"]));
            var (status, body) = fake._answers.TryDequeue(out var answer) ? answer : (200, "Message queued. You will receive it in a few seconds.");
            return Results.Text(body, "text/html", statusCode: status);
        });
        await fake._server.StartAsync();
        var address = fake._server.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        fake.Url = $"{address}/whatsapp.php";
        return fake;
    }

    /// <summary>The next requests get these answers, in order; the ones after them are queued.</summary>
    public void Answer(params (int Status, string Body)[] answers)
    {
        foreach (var answer in answers)
            _answers.Enqueue(answer);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();
}
