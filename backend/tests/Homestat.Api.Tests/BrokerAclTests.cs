using Homestat.Api.Tests.Harness;
using MQTTnet;
using MQTTnet.Formatter;
using MQTTnet.Protocol;

namespace Homestat.Api.Tests;

// The broker's ACL, tested on the real broker with the repo's config. The clients speak MQTT 5, where the broker
// answers a refused publish or subscription with "not authorized" instead of dropping it silently. Each test keeps a
// backend client subscribed to its Devices' topics, so an allowed publish always has a subscriber and is answered with
// plain success. Publishes are empty and not retained: the backends of tests running alongside ignore empty messages,
// and nothing is left on the broker.
public sealed class BrokerAclTests(Infrastructure infra)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_device_receives_the_update_command_the_backend_sends_it()
    {
        const string command = """{"url":"http://backend:8080/api/firmware/download/q7XyM2pLs9Tk","sha256":"9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08"}""";
        var id = FakeDevice.NewId();
        using var device = await ConnectAsync(id, "device", Infrastructure.DevicePassword);
        var received = new TaskCompletionSource<(string Topic, string Payload)>();
        device.ApplicationMessageReceivedAsync += e =>
        {
            received.TrySetResult((e.ApplicationMessage.Topic, e.ApplicationMessage.ConvertPayloadToString()));
            return Task.CompletedTask;
        };
        using var backend = await ConnectAsync("backend-" + id, "backend", Infrastructure.BackendPassword);

        var subscribed = await device.SubscribeAsync($"homestat/devices/{id}/ota", MqttQualityOfServiceLevel.AtLeastOnce, Cancel);
        var published = await PublishAsync(backend, $"homestat/devices/{id}/ota", command);

        Assert.Equal(MqttClientSubscribeResultCode.GrantedQoS1, subscribed.Items.Single().ResultCode);
        Assert.Equal(MqttClientPublishReasonCode.Success, published);
        Assert.Equal(($"homestat/devices/{id}/ota", command), await received.Task.WaitAsync(Eventually.Timeout, Cancel));
    }

    [Fact]
    public async Task A_device_login_cannot_send_another_device_an_update_command()
    {
        var target = FakeDevice.NewId();
        using var watch = await WatchAsync(target);
        using var other = await ConnectAsync(FakeDevice.NewId(), "device", Infrastructure.DevicePassword);

        Assert.Equal(MqttClientPublishReasonCode.NotAuthorized, await PublishAsync(other, $"homestat/devices/{target}/ota"));
    }

    [Fact]
    public async Task A_device_cannot_send_itself_an_update_command()
    {
        var id = FakeDevice.NewId();
        using var watch = await WatchAsync(id);
        using var device = await ConnectAsync(id, "device", Infrastructure.DevicePassword);

        Assert.Equal(MqttClientPublishReasonCode.NotAuthorized, await PublishAsync(device, $"homestat/devices/{id}/ota"));
    }

    // Mosquitto grants every subscription and checks read access as it delivers each message. It delivers one
    // client's messages in the order it sent them, so once the Device's own command has arrived, the other's never will.
    [Fact]
    public async Task A_device_cannot_read_another_devices_update_commands()
    {
        var id = FakeDevice.NewId();
        var other = FakeDevice.NewId();
        using var device = await ConnectAsync(id, "device", Infrastructure.DevicePassword);
        var received = new List<string>();
        var own = new TaskCompletionSource();
        device.ApplicationMessageReceivedAsync += e =>
        {
            lock (received)
                received.Add(e.ApplicationMessage.Topic);
            if (e.ApplicationMessage.Topic == $"homestat/devices/{id}/ota")
                own.TrySetResult();
            return Task.CompletedTask;
        };
        await device.SubscribeAsync($"homestat/devices/{other}/ota", MqttQualityOfServiceLevel.AtLeastOnce, Cancel);
        await device.SubscribeAsync($"homestat/devices/{id}/ota", MqttQualityOfServiceLevel.AtLeastOnce, Cancel);
        using var backend = await ConnectAsync("backend-" + id, "backend", Infrastructure.BackendPassword);

        await PublishAsync(backend, $"homestat/devices/{other}/ota");
        await PublishAsync(backend, $"homestat/devices/{id}/ota");

        await own.Task.WaitAsync(Eventually.Timeout, Cancel);
        lock (received)
            Assert.Equal([$"homestat/devices/{id}/ota"], received);
    }

    [Theory]
    [InlineData("announce", MqttClientPublishReasonCode.Success)]
    [InlineData("status", MqttClientPublishReasonCode.Success)]
    [InlineData("readings", MqttClientPublishReasonCode.Success)]
    [InlineData("anything-else", MqttClientPublishReasonCode.NotAuthorized)]
    public async Task A_device_publishes_only_its_own_announce_status_and_readings(string kind, MqttClientPublishReasonCode expected)
    {
        var id = FakeDevice.NewId();
        var other = FakeDevice.NewId();
        using var watch = await WatchAsync(id, other);
        using var device = await ConnectAsync(id, "device", Infrastructure.DevicePassword);

        Assert.Equal(expected, await PublishAsync(device, $"homestat/devices/{id}/{kind}"));
        Assert.Equal(MqttClientPublishReasonCode.NotAuthorized, await PublishAsync(device, $"homestat/devices/{other}/{kind}"));
    }

    // A backend client subscribed to every topic of these Devices.
    private async Task<IMqttClient> WatchAsync(params string[] ids)
    {
        var watch = await ConnectAsync("backend-" + FakeDevice.NewId(), "backend", Infrastructure.BackendPassword);
        foreach (var id in ids)
            await watch.SubscribeAsync($"homestat/devices/{id}/+", MqttQualityOfServiceLevel.AtLeastOnce, Cancel);
        return watch;
    }

    private async Task<IMqttClient> ConnectAsync(string clientId, string username, string password)
    {
        var client = new MqttClientFactory().CreateMqttClient();
        await client.ConnectAsync(new MqttClientOptionsBuilder()
            .WithTcpServer(infra.MqttHost, infra.MqttPort)
            .WithClientId(clientId)
            .WithCredentials(username, password)
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .Build(), Cancel);
        return client;
    }

    private static async Task<MqttClientPublishReasonCode> PublishAsync(IMqttClient client, string topic, string payload = "")
    {
        var result = await client.PublishAsync(new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build(), Cancel);
        return result.ReasonCode;
    }
}
