using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class LiveReadingsTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Kitchen","sensors":[
          {"key":"dht11","metrics":[
            {"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30},
            {"key":"humidity","name":"Humidity","unit":"%","kind":"numeric","interval":30}]},
          {"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
        """;

    // 1796904000000 ms after the Unix epoch.
    private static readonly DateTimeOffset DeviceTime = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_published_reading_becomes_the_devices_latest_reading()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await AnnouncedDeviceAsync(app);
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));

        await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":21.5,"motion":true}}""");

        var latest = await app.WaitForLatestReadingsAsync(device.Id, r => r.Count == 2);
        var temperature = latest.Single(r => r.Metric == "temperature");
        Assert.Equal(21.5, temperature.Value.GetDouble());
        Assert.Equal(DeviceTime, temperature.Time);
        Assert.Equal(HomestatApp.Start.AddMinutes(1), temperature.ReceivedAt);
        Assert.True(latest.Single(r => r.Metric == "motion").Value.GetBoolean());
    }

    [Fact]
    public async Task The_latest_reading_is_the_one_received_last()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await AnnouncedDeviceAsync(app);

        await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":21.5,"humidity":40}}""");
        await app.WaitForLatestReadingsAsync(device.Id, r => r.Count == 2);
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));
        await device.ReadingsAsync("""{"ts":1796904030000,"values":{"temperature":22}}""");

        var latest = await app.WaitForLatestReadingsAsync(device.Id, r => r.Any(x => x.Metric == "temperature" && x.Value.GetDouble() == 22));
        Assert.Equal(40, latest.Single(r => r.Metric == "humidity").Value.GetDouble());
        Assert.Equal(2, latest.Count);
    }

    [Fact]
    public async Task A_published_reading_appears_on_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await AnnouncedDeviceAsync(app);
        await using var events = await app.OpenEventsAsync();
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));

        await device.ReadingsAsync("""{"ts":1796904000000,"values":{"temperature":21.5}}""");

        var received = await events.WaitForAsync("readings-received", device.Id);
        Assert.NotNull(received.Id);
        var reading = Assert.Single(received.As<List<ReadingView>>());
        Assert.Equal("temperature", reading.Metric);
        Assert.Equal(21.5, reading.Value.GetDouble());
        Assert.Equal(DeviceTime, reading.Time);
        Assert.Equal(HomestatApp.Start.AddMinutes(1), reading.ReceivedAt);
    }

    private static async Task<FakeDevice> AnnouncedDeviceAsync(HomestatApp app)
    {
        var device = app.Device();
        await device.AnnounceAsync(Announce);
        await app.WaitForDeviceAsync(device.Id);
        return device;
    }
}
