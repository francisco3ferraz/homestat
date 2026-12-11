using System.Collections.Concurrent;
using Homestat.Api.Notifications;

namespace Homestat.Api.Tests.Harness;

public sealed record Delivered(string Phone, string ApiKey, string Text);

// Stands in for CallMeBot: records what it delivers, and fails the way a test tells it to.
public sealed class FakeNotifier : INotifier
{
    private readonly ConcurrentQueue<SendResult> _scripted = new();
    private readonly ConcurrentQueue<Delivered> _delivered = new();
    private int _attempts;

    public TimeSpan Spacing => TimeSpan.FromSeconds(10);

    public IReadOnlyCollection<Delivered> Delivered => _delivered;

    public int Attempts => _attempts;

    /// <summary>The next sends end like this, in order; the ones after them are delivered.</summary>
    public void Script(params SendResult[] results)
    {
        foreach (var result in results)
            _scripted.Enqueue(result);
    }

    public Task<SendResult> SendAsync(string phone, string apiKey, string text, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _attempts);
        if (_scripted.TryDequeue(out var result))
            return Task.FromResult(result);
        _delivered.Enqueue(new Delivered(phone, apiKey, text));
        return Task.FromResult(SendResult.Sent);
    }
}
