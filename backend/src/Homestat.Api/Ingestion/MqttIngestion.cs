using System.Buffers;
using System.Text.Json;
using Homestat.Api.Firmware;
using Homestat.Api.Status;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;

namespace Homestat.Api.Ingestion;

public sealed class MqttIngestion(IOptions<MqttOptions> options, MessageRouter router, SystemStatusMonitor status, ILogger<MqttIngestion> log)
    : BackgroundService, IHealthCheck
{
    public const string TopicFilter = "homestat/devices/+/+";

    private static readonly TimeSpan MinRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromSeconds(30);

    private volatile bool _subscribed;
    private IMqttClient? _client;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var mqtt = options.Value;
        var factory = new MqttClientFactory();
        using var client = factory.CreateMqttClient();
        _client = client;
        var clientOptions = new MqttClientOptionsBuilder()
            .WithTcpServer(mqtt.Host, mqtt.Port)
            .WithClientId(mqtt.ClientId)
            .WithCredentials(mqtt.Username, mqtt.Password)
            .WithCleanSession()
            .Build();

        client.ApplicationMessageReceivedAsync += e =>
            router.RouteAsync(e.ApplicationMessage.Topic, e.ApplicationMessage.Payload.ToArray(), e.ApplicationMessage.Retain);

        TaskCompletionSource disconnected = new();
        client.DisconnectedAsync += _ =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };

        var retry = MinRetry;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await client.ConnectAsync(clientOptions, stoppingToken);
                await client.SubscribeAsync(factory.CreateSubscribeOptionsBuilder()
                    .WithTopicFilter(TopicFilter, MqttQualityOfServiceLevel.AtLeastOnce)
                    .Build(), stoppingToken);
                // Before the health check passes, so the backend is ready only once its status says connected.
                status.BrokerChanged(true);
                _subscribed = true;
                retry = MinRetry;
                log.LogInformation("Subscribed to {TopicFilter} on {Host}:{Port}", TopicFilter, mqtt.Host, mqtt.Port);

                await disconnected.Task.WaitAsync(stoppingToken);
                log.LogWarning("Lost the connection to the MQTT broker");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Can't reach the MQTT broker at {Host}:{Port}, retrying in {Delay}", mqtt.Host, mqtt.Port, retry);
            }

            _subscribed = false;
            status.BrokerChanged(false);
            try
            {
                await Task.Delay(retry, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            retry = TimeSpan.FromTicks(Math.Min(retry.Ticks * 2, MaxRetry.Ticks));
        }

        _subscribed = false;
        if (client.IsConnected)
            await client.DisconnectAsync();
    }

    /// <summary>
    /// Deletes the announce the broker keeps for a Device, so it is not replayed when the backend next subscribes.
    /// </summary>
    /// <returns>False when the broker can't be reached.</returns>
    public async Task<bool> ClearRetainedAnnounceAsync(string deviceId, CancellationToken cancellationToken)
    {
        if (_client is not { IsConnected: true } client)
            return false;
        // An empty retained message is how MQTT deletes a retained one.
        var clear = new MqttApplicationMessageBuilder()
            .WithTopic($"homestat/devices/{deviceId}/announce")
            .WithRetainFlag()
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        try
        {
            return (await client.PublishAsync(clear, cancellationToken)).IsSuccess;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Couldn't clear the retained announce of Device {DeviceId}", deviceId);
            return false;
        }
    }

    /// <summary>Publishes an update command to a Device, at QoS 1 and not retained: a Device offline now never gets it.</summary>
    /// <returns>False when the broker can't be reached.</returns>
    public async Task<bool> SendUpdateCommandAsync(string deviceId, UpdateCommand command, CancellationToken cancellationToken)
    {
        if (_client is not { IsConnected: true } client)
            return false;
        var message = new MqttApplicationMessageBuilder()
            .WithTopic($"homestat/devices/{deviceId}/ota")
            .WithPayload(JsonSerializer.SerializeToUtf8Bytes(command, JsonOptions))
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        try
        {
            return (await client.PublishAsync(message, cancellationToken)).IsSuccess;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Couldn't send Device {DeviceId} an update command", deviceId);
            return false;
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(_subscribed
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Not subscribed to the MQTT broker"));
}

public static class MqttIngestionExtensions
{
    public static IHostApplicationBuilder AddMqttIngestion(this IHostApplicationBuilder builder)
    {
        builder.Services.Configure<MqttOptions>(builder.Configuration.GetSection("Mqtt"));
        builder.Services.AddSingleton<MessageRouter>();
        builder.Services.AddSingleton<MqttIngestion>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<MqttIngestion>());
        builder.Services.AddHealthChecks().AddCheck<MqttIngestion>("mqtt");
        return builder;
    }
}
