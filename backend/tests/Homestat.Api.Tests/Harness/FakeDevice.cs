using System.Text;
using MQTTnet;
using MQTTnet.Protocol;

namespace Homestat.Api.Tests.Harness;

// A Device on the real broker, connecting the way firmware does: the shared
// device credential, its Device ID as client ID, and an offline last-will.
public sealed class FakeDevice(string id, string host, int port, string password) : IAsyncDisposable
{
    private IMqttClient _client = new MqttClientFactory().CreateMqttClient();
    private bool _dropped;

    public string Id { get; } = id;

    public static string NewId() => Convert.ToHexStringLower(Guid.NewGuid().ToByteArray()[..6]);

    public async Task ConnectAsync()
    {
        if (_client.IsConnected)
            return;
        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(host, port)
            .WithClientId(Id)
            .WithCredentials("device", password)
            .WithWillTopic(Topic("status"))
            .WithWillPayload("""{"state":"offline"}""")
            .WithWillRetain()
            .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        await _client.ConnectAsync(options);
    }

    /// <summary>Loses the connection without saying goodbye, as a Device does when it loses power, so the broker publishes its last-will.</summary>
    public void Drop()
    {
        _client.Dispose();
        _client = new MqttClientFactory().CreateMqttClient();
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
