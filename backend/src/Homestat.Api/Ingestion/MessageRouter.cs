using System.Text.RegularExpressions;
using Homestat.Api.Alerts;
using Homestat.Api.Contract;
using System.Text.Json;
using Homestat.Api.Devices;
using Homestat.Api.Metrics;
using Homestat.Api.Readings;

namespace Homestat.Api.Ingestion;

public sealed partial class MessageRouter(DeviceRegistry devices, MetricCatalog metrics, ReadingStore readings, AlertService alerts, TimeProvider clock, ILogger<MessageRouter> log)
{
    // A retained message is the broker replaying old state when we subscribe,
    // not the Device talking now, so it must not count as the Device being seen.
    public async Task RouteAsync(string topic, byte[] payload, bool retained)
    {
        try
        {
            // The backend's own update commands come back to it on the same subscription as everything Devices say.
            if (topic.EndsWith("/ota", StringComparison.Ordinal))
                return;
            var match = TopicPattern().Match(topic);
            if (!match.Success || !Enum.TryParse<MessageKind>(match.Groups["kind"].Value, ignoreCase: true, out var kind))
            {
                log.LogWarning("Dropped message on unexpected topic {Topic}", topic);
                return;
            }

            var deviceId = match.Groups["id"].Value;
            // An empty message is a retained message being deleted (the backend does this when a Device is forgotten), not the Device talking.
            if (payload.Length == 0)
                return;
            if (ContractValidator.Validate(kind, payload) is { } problem)
            {
                log.LogWarning("Dropped invalid {Kind} from Device {DeviceId}: {Problem}", kind, deviceId, problem);
                return;
            }

            DateTimeOffset? seenAt = retained ? null : clock.GetUtcNow();
            switch (kind)
            {
                case MessageKind.Announce:
                    var announce = Messages.Parse<AnnounceMessage>(payload);
                    await devices.RecordAnnounceAsync(deviceId, announce, clock.GetUtcNow(), seenAt);
                    await metrics.RecordAnnounceAsync(deviceId, announce);
                    break;
                case MessageKind.Status:
                    var online = Messages.Parse<StatusMessage>(payload).Online;
                    // "offline" is usually the last-will, sent by the broker after the Device has gone quiet.
                    await devices.RecordStatusAsync(deviceId, online, online ? seenAt : null);
                    break;
                case MessageKind.Readings when seenAt is { } at:
                    await devices.RecordSeenAsync(deviceId, at);
                    var received = ToReadings(deviceId, Messages.Parse<ReadingsMessage>(payload), at);
                    var held = await metrics.HeldMetricsAsync(deviceId);
                    await readings.AddAsync(received, held);
                    // A held Reading may be in a different unit from the Metric's, so it must neither fire nor resolve an Alert.
                    await alerts.RecordReadingsAsync(received.Where(r => !held.Contains(r.Metric)));
                    break;
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Failed to ingest message on {Topic}", topic);
        }
    }

    private static List<Reading> ToReadings(string deviceId, ReadingsMessage message, DateTimeOffset receivedAt)
    {
        var time = DateTimeOffset.FromUnixTimeMilliseconds(message.Ts);
        return message.Values
            .Select(v => new Reading(deviceId, v.Key, v.Value.ValueKind == JsonValueKind.Number ? v.Value.GetDouble() : v.Value.GetBoolean(), time, receivedAt))
            .ToList();
    }

    [GeneratedRegex("^homestat/devices/(?<id>[0-9a-f]{12})/(?<kind>announce|readings|status)$")]
    private static partial Regex TopicPattern();
}
