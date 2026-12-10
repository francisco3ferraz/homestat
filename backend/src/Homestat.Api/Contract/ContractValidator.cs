using System.Text.Json;
using Json.Schema;

namespace Homestat.Api.Contract;

public enum MessageKind { Announce, Readings, Status }

// Checks incoming messages against the contract's JSON Schemas, plus the rules
// the schemas can't express.
public static class ContractValidator
{
    private static readonly Lazy<Dictionary<MessageKind, JsonSchema>> Schemas = new(() =>
        Enum.GetValues<MessageKind>().ToDictionary(kind => kind, Load));

    // Returns null when the payload is valid, otherwise why it isn't.
    public static string? Validate(MessageKind kind, ReadOnlySpan<byte> payload)
    {
        JsonDocument doc;
        try
        {
            var reader = new Utf8JsonReader(payload);
            doc = JsonDocument.ParseValue(ref reader);
        }
        catch (JsonException ex)
        {
            return $"not JSON: {ex.Message}";
        }

        using (doc)
        {
            var result = Schemas.Value[kind].Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (!result.IsValid)
                return Describe(result);
            return kind == MessageKind.Announce ? CheckUniqueKeys(doc.RootElement) : null;
        }
    }

    private static string? CheckUniqueKeys(JsonElement announce)
    {
        var sensors = new HashSet<string>();
        var metrics = new HashSet<string>();
        foreach (var sensor in announce.GetProperty("sensors").EnumerateArray())
        {
            var sensorKey = sensor.GetProperty("key").GetString()!;
            if (!sensors.Add(sensorKey))
                return $"sensor key '{sensorKey}' appears more than once";
            foreach (var metric in sensor.GetProperty("metrics").EnumerateArray())
            {
                var metricKey = metric.GetProperty("key").GetString()!;
                if (!metrics.Add(metricKey))
                    return $"metric key '{metricKey}' appears more than once";
            }
        }
        return null;
    }

    private static string Describe(EvaluationResults result) =>
        string.Join("; ", (result.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Values.Select(error => $"{d.InstanceLocation}: {error}"))
            .DefaultIfEmpty("does not match the schema"));

    private static JsonSchema Load(MessageKind kind)
    {
        var name = $"contract/{kind.ToString().ToLowerInvariant()}.schema.json";
        using var stream = typeof(ContractValidator).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded schema {name}");
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }
}
