using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MQTTnet;
using MQTTnet.Protocol;

namespace Homestat.Api.Tests.Harness;

// A Device on the real broker, connecting the way firmware does: the shared device credential, its Device ID as
// client ID, an offline last-will, and a subscription to its own update commands made before it publishes anything.
// It downloads an update command's URL from the backend under test.
public sealed class FakeDevice : IAsyncDisposable
{
    // Strict, so a command carrying anything the contract doesn't define fails the test that reads it.
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    private readonly string _host;
    private readonly int _port;
    private readonly string _password;
    private readonly HttpClient? _downloads;
    private readonly ConcurrentQueue<UpdateCommand> _commands = new();
    private IMqttClient _client;
    private bool _dropped;

    /// <param name="downloads">Reaches the backend under test, to download what update commands point at.</param>
    public FakeDevice(string id, string host, int port, string password, HttpClient? downloads)
    {
        Id = id;
        _host = host;
        _port = port;
        _password = password;
        _downloads = downloads;
        _client = NewClient();
    }

    public string Id { get; }

    public static string NewId() => Convert.ToHexStringLower(Guid.NewGuid().ToByteArray()[..6]);

    public async Task ConnectAsync()
    {
        if (_client.IsConnected)
            return;
        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(_host, _port)
            .WithClientId(Id)
            .WithCredentials("device", _password)
            .WithWillTopic(Topic("status"))
            .WithWillPayload("""{"state":"offline"}""")
            .WithWillRetain()
            .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        await _client.ConnectAsync(options);
        await _client.SubscribeAsync(Topic("ota"), MqttQualityOfServiceLevel.AtLeastOnce);
    }

    private IMqttClient NewClient()
    {
        var client = new MqttClientFactory().CreateMqttClient();
        client.ApplicationMessageReceivedAsync += e =>
        {
            _commands.Enqueue(JsonSerializer.Deserialize<UpdateCommand>(e.ApplicationMessage.ConvertPayloadToString(), Strict)!);
            return Task.CompletedTask;
        };
        return client;
    }

    /// <summary>Every update command received so far, oldest first.</summary>
    public IReadOnlyCollection<UpdateCommand> UpdateCommands => _commands;

    public Task<UpdateCommand> WaitForUpdateCommandAsync() =>
        Eventually.Get(() => Task.FromResult(_commands.FirstOrDefault()), $"an update command to device {Id}");

    /// <summary>Downloads a URL, as a Device does the one in an update command.</summary>
    public Task<HttpResponseMessage> DownloadAsync(string url) =>
        (_downloads ?? throw new InvalidOperationException("This Device was made without a backend to download from.")).GetAsync(url);

    /// <summary>Loses the connection without saying goodbye, as a Device does when it loses power, so the broker publishes its last-will.</summary>
    public void Drop()
    {
        _client.Dispose();
        _client = NewClient();
        _dropped = true;
    }

    public Task AnnounceAsync(string json) => PublishAsync("announce", json);

    public Task StatusAsync(string state) => PublishAsync("status", $$"""{"state":"{{state}}"}""");

    public Task ReadingsAsync(string json) => PublishAsync("readings", json);

    /// <param name="taken">When the Device took the Readings, by its own clock: the message's "ts".</param>
    /// <param name="values">The message's "values" object, as JSON.</param>
    public Task ReadingsAsync(DateTimeOffset taken, string values) =>
        ReadingsAsync($"{{\"ts\":{taken.ToUnixTimeMilliseconds()},\"values\":{values}}}");

    // Publishes with the retain flag and QoS the contract gives each topic.
    public async Task PublishAsync(string kind, string payload)
    {
        await ConnectAsync();
        var retained = kind is "announce" or "status";
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(Topic(kind))
            .WithPayload(Encoding.UTF8.GetBytes(payload))
            .WithRetainFlag(retained)
            .WithQualityOfServiceLevel(retained ? MqttQualityOfServiceLevel.AtLeastOnce : MqttQualityOfServiceLevel.AtMostOnce)
            .Build();
        await _client.PublishAsync(message);
    }

    private string Topic(string kind) => $"homestat/devices/{Id}/{kind}";

    // Deletes its retained announce and status first, so the broker doesn't replay this Device to the backends of
    // tests that start later. A test that disposes a Device to reboot it announces again anyway. A dropped Device
    // reconnects to do so.
    public async ValueTask DisposeAsync()
    {
        if (_dropped)
            await ConnectAsync();
        if (_client.IsConnected)
        {
            await PublishAsync("announce", "");
            await PublishAsync("status", "");
            await _client.DisconnectAsync();
        }
        _client.Dispose();
    }
}

/// <summary>An update command as the contract's ota.schema.json gives it.</summary>
public sealed record UpdateCommand(string Url, string Sha256);
