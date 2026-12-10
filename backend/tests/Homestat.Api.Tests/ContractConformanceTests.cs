using System.Text.Json;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class ContractConformanceTests(SharedApp shared) : IClassFixture<SharedApp>
{
    private const string Baseline = """
        {"name":"Baseline","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private HomestatApp App => shared.App;

    public static TheoryData<string> Valid(string kind) => Examples("valid", kind);

    public static TheoryData<string> Invalid() =>
        new(new[] { "announce", "readings", "status" }.SelectMany(kind => Examples("invalid", kind)));

    [Theory]
    [MemberData(nameof(Valid), "announce")]
    public async Task Accepts_valid_announce(string example)
    {
        await using var device = App.Device();
        var announce = Read(example);

        await device.AnnounceAsync(announce);

        var found = await App.WaitForDeviceAsync(device.Id);
        var expected = JsonDocument.Parse(announce).RootElement;
        Assert.Equal(expected.TryGetProperty("name", out var name) ? name.GetString() : null, found.Name);
        Assert.Equal(
            expected.GetProperty("sensors").EnumerateArray().Select(s => s.GetProperty("key").GetString()),
            found.Sensors.Select(s => s.Key));
    }

    [Theory]
    [MemberData(nameof(Valid), "status")]
    public async Task Accepts_valid_status(string example)
    {
        await using var device = await AnnouncedDeviceAsync();
        var status = Read(example);
        var online = JsonDocument.Parse(status).RootElement.GetProperty("state").GetString() == "online";
        await device.StatusAsync(online ? "offline" : "online");
        await App.WaitForDeviceAsync(device.Id, d => d.Online != online);

        await device.PublishAsync("status", status);

        await App.WaitForDeviceAsync(device.Id, d => d.Online == online);
    }

    [Theory]
    [MemberData(nameof(Valid), "readings")]
    public async Task Accepts_valid_readings(string example)
    {
        await using var device = await AnnouncedDeviceAsync();
        var now = App.Clock.GetUtcNow().AddMinutes(1);
        App.Clock.SetUtcNow(now);

        await device.ReadingsAsync(Read(example));

        await App.WaitForDeviceAsync(device.Id, d => d.LastSeenAt == now);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task Drops_invalid_message(string example)
    {
        var kind = example.Split('/')[1];
        await using var device = await AnnouncedDeviceAsync();
        await device.StatusAsync("online");
        var before = await App.WaitForDeviceAsync(device.Id, d => d.Online);
        App.Clock.SetUtcNow(App.Clock.GetUtcNow().AddMinutes(1));

        await device.PublishAsync(kind, Read(example));

        await WaitForDropAsync(device, kind);
        AssertUnchanged(before, await App.GetDeviceAsync(device.Id));
    }

    [Fact]
    public async Task Drops_announce_repeating_a_metric_key_across_sensors()
    {
        await using var device = await AnnouncedDeviceAsync();
        var before = await App.WaitForDeviceAsync(device.Id);

        await device.AnnounceAsync("""
            {"sensors":[
              {"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]},
              {"key":"ds18b20","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}
            ]}
            """);

        await WaitForDropAsync(device, "announce");
        AssertUnchanged(before, await App.GetDeviceAsync(device.Id));
    }

    [Fact]
    public async Task Drops_payload_that_is_not_json_and_keeps_ingesting()
    {
        await using var device = await AnnouncedDeviceAsync();

        await device.PublishAsync("status", "online");
        await WaitForDropAsync(device, "status");

        await device.StatusAsync("online");
        await App.WaitForDeviceAsync(device.Id, d => d.Online);
    }

    private async Task<FakeDevice> AnnouncedDeviceAsync()
    {
        var device = App.Device();
        await device.AnnounceAsync(Baseline);
        await App.WaitForDeviceAsync(device.Id);
        return device;
    }

    private Task WaitForDropAsync(FakeDevice device, string kind) =>
        App.Logs.WaitForAsync(
            e => e.Message.StartsWith($"Dropped invalid {kind} from Device {device.Id}", StringComparison.OrdinalIgnoreCase),
            $"the dropped {kind} from {device.Id} to be logged");

    private static void AssertUnchanged(DeviceView before, DeviceView? after)
    {
        Assert.NotNull(after);
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(before.Online, after.Online);
        Assert.Equal(before.LastSeenAt, after.LastSeenAt);
        Assert.Equivalent(before.Sensors, after.Sensors, strict: true);
    }

    private static readonly string ExamplesDir = System.IO.Path.Combine(AppContext.BaseDirectory, "contract-examples");

    // Examples are named by their path under the contract's examples folder, e.g. "invalid/status/bare-string.json".
    private static TheoryData<string> Examples(string validity, string kind) =>
        new(Directory.GetFiles(System.IO.Path.Combine(ExamplesDir, validity, kind), "*.json")
            .Select(f => $"{validity}/{kind}/{System.IO.Path.GetFileName(f)}")
            .Order());

    private static string Read(string example) => File.ReadAllText(System.IO.Path.Combine(ExamplesDir, example));
}
