using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Homestat.Api.Live;

/// <summary>
/// Everything that changes in the home, as server-sent events. Recent events are kept in memory
/// so a client that reconnects with the ID of the last event it saw gets the ones it missed.
/// </summary>
public sealed class LiveEvents(IOptions<JsonOptions> json)
{
    /// <summary>Tells the client it may have missed events that can't be replayed, so it must reload what it shows.</summary>
    public const string Resync = "resync";

    private const int Kept = 10_000;
    private const int MaxBehind = 1_000;

    // Event IDs restart when the backend does, so each run gets its own prefix: an ID from an
    // earlier run can't be mistaken for one from this run.
    private readonly string _run = Guid.NewGuid().ToString("N")[..8];
    private readonly Lock _lock = new();
    private readonly Queue<(long Sequence, SseItem<string> Item)> _recent = new();
    private readonly List<ChannelWriter<SseItem<string>>> _subscribers = [];
    private long _sequence;

    public void Publish<T>(string type, T data)
    {
        var payload = JsonSerializer.Serialize(data, json.Value.SerializerOptions);
        lock (_lock)
        {
            var item = new SseItem<string>(payload, type) { EventId = Id(++_sequence) };
            _recent.Enqueue((_sequence, item));
            if (_recent.Count > Kept)
                _recent.Dequeue();
            foreach (var subscriber in _subscribers)
            {
                // A client this far behind is cut off rather than buffered without limit; it reconnects and catches up by replay.
                if (!subscriber.TryWrite(item))
                    subscriber.TryComplete();
            }
        }
    }

    /// <param name="lastEventId">The ID of the last event the client saw, or null for a new client.</param>
    /// <returns>The events after <paramref name="lastEventId"/>, or a <see cref="Resync"/> when they can't be replayed, then each new event as it happens.</returns>
    public async IAsyncEnumerable<SseItem<string>> SubscribeAsync(string? lastEventId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<SseItem<string>>(new BoundedChannelOptions(MaxBehind) { SingleReader = true });
        List<SseItem<string>> missed;
        lock (_lock)
        {
            missed = Missed(lastEventId)
                ?? [new SseItem<string>("{}", Resync) { EventId = Id(_sequence) }];
            _subscribers.Add(channel.Writer);
        }

        try
        {
            foreach (var item in missed)
                yield return item;
            await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken))
                yield return item;
        }
        finally
        {
            lock (_lock)
                _subscribers.Remove(channel.Writer);
        }
    }

    // Null when the events after lastEventId are no longer all kept, or it isn't an ID from this run.
    private List<SseItem<string>>? Missed(string? lastEventId)
    {
        if (lastEventId?.Split(':') is not [var run, var number] || run != _run || !long.TryParse(number, out var last) || last > _sequence)
            return null;
        var oldestKept = _recent.TryPeek(out var oldest) ? oldest.Sequence : _sequence + 1;
        if (last < oldestKept - 1)
            return null;
        return _recent.Where(e => e.Sequence > last).Select(e => e.Item).ToList();
    }

    private string Id(long sequence) => $"{_run}:{sequence}";
}
