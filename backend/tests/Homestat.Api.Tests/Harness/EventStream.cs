using System.Collections.Concurrent;
using System.Net.ServerSentEvents;
using System.Text.Json;

namespace Homestat.Api.Tests.Harness;

public sealed record LiveEvent(string? Id, string Type, string Data)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public T As<T>() => JsonSerializer.Deserialize<T>(Data, Options)!;

    // Every backend under test shares one broker, so its stream also carries other tests' Devices.
    // An Alert has an ID of its own, so an event about one names its Device as deviceId.
    public bool IsAbout(string deviceId)
    {
        using var data = JsonDocument.Parse(Data);
        var root = data.RootElement;
        return root.ValueKind switch
        {
            JsonValueKind.Array => root.EnumerateArray().Any(r => r.GetProperty("deviceId").GetString() == deviceId),
            JsonValueKind.Object => (root.TryGetProperty("deviceId", out var id) || root.TryGetProperty("id", out id)) && id.GetString() == deviceId,
            _ => false,
        };
    }
}

// The backend's SSE stream as the dashboard sees it: every event received so far, in order.
public sealed class EventStream : IAsyncDisposable
{
    private readonly HttpResponseMessage _response;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<LiveEvent> _received = new();
    private readonly Task _reading;

    private EventStream(HttpResponseMessage response)
    {
        _response = response;
        _reading = ReadAsync();
    }

    public IReadOnlyCollection<LiveEvent> Received => _received;

    public IReadOnlyList<LiveEvent> About(string deviceId) => _received.Where(e => e.IsAbout(deviceId)).ToList();

    public static async Task<EventStream> OpenAsync(HttpClient api, string? lastEventId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/events");
        if (lastEventId is not null)
            request.Headers.Add("Last-Event-ID", lastEventId);
        var response = await api.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        return new EventStream(response);
    }

    public Task<LiveEvent> WaitForAsync(string type, Func<LiveEvent, bool>? match = null) =>
        Eventually.Get(() => Task.FromResult(_received.FirstOrDefault(e => e.Type == type && (match is null || match(e)))),
            $"a {type} event");

    public Task<LiveEvent> WaitForAsync(string type, string deviceId, Func<LiveEvent, bool>? match = null) =>
        WaitForAsync(type, e => e.IsAbout(deviceId) && (match is null || match(e)));

    private async Task ReadAsync()
    {
        try
        {
            var body = await _response.Content.ReadAsStreamAsync(_stop.Token);
            await foreach (var item in SseParser.Create(body).EnumerateAsync(_stop.Token))
                _received.Enqueue(new LiveEvent(item.EventId, item.EventType, item.Data));
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _response.Dispose();
        await _reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _stop.Dispose();
    }
}
