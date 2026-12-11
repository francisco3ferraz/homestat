using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class HistoryTests(Infrastructure infra)
{
    private const string Announce = """
        {"name":"Kitchen","sensors":[
          {"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]},
          {"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":60}]}]}
        """;

    private static readonly DateTimeOffset Start = HomestatApp.Start;

    private static string Message(DateTimeOffset taken, string values) => $"{{\"ts\":{taken.ToUnixTimeMilliseconds()},\"values\":{values}}}";

    [Fact]
    public async Task A_short_range_returns_the_raw_readings_in_device_time_order()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);

        app.Clock.SetUtcNow(Start.AddMinutes(1));
        await device.ReadingsAsync(Message(Start.AddMinutes(1), """{"temperature":21.5,"motion":true}"""));
        app.Clock.SetUtcNow(Start.AddMinutes(2));
        await device.ReadingsAsync(Message(Start.AddMinutes(2), """{"temperature":22}"""));

        var history = await app.WaitForHistoryAsync(device.Id, "temperature", Start, Start.AddHours(1), h => h.Readings.Count == 2);
        Assert.Equal("raw", history.Resolution);
        Assert.Empty(history.Hours);
        Assert.Equal([Start.AddMinutes(1), Start.AddMinutes(2)], history.Readings.Select(r => r.Time));
        Assert.Equal([21.5, 22], history.Readings.Select(r => r.Value.GetDouble()));
        Assert.All(history.Readings, r => Assert.Equal("temperature", r.Metric));

        var motion = await app.GetHistoryAsync(device.Id, "motion", Start, Start.AddHours(1));
        Assert.True(Assert.Single(motion.Readings).Value.GetBoolean());
    }

    [Fact]
    public async Task A_long_range_returns_hourly_min_avg_and_max_by_receive_time()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);

        await PublishAsync(app, device, Start.AddMinutes(10), """{"temperature":20,"motion":true}""");
        await PublishAsync(app, device, Start.AddMinutes(20), """{"temperature":23,"motion":false}""");
        await PublishAsync(app, device, Start.AddMinutes(30), """{"temperature":21,"motion":true}""");
        await PublishAsync(app, device, Start.AddMinutes(40), """{"motion":true}""");
        await PublishAsync(app, device, Start.AddMinutes(70), """{"temperature":30}""");

        var temperature = await app.WaitForHistoryAsync(device.Id, "temperature", Start.AddDays(-6), Start.AddDays(1),
            h => h.Hours.Count == 2 && h.Hours[0].Max == 23);
        Assert.Equal("hourly", temperature.Resolution);
        Assert.Empty(temperature.Readings);
        Assert.Equal([new HourView(Start, 20, 21.333333333333332, 23), new HourView(Start.AddHours(1), 30, 30, 30)], temperature.Hours);

        var motion = await app.GetHistoryAsync(device.Id, "motion", Start.AddDays(-6), Start.AddDays(1));
        Assert.Equal([new HourView(Start, 0, 0.75, 1)], motion.Hours);
    }

    [Fact]
    public async Task Hourly_summaries_outlive_raw_readings_and_serve_ranges_older_than_30_days()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        await PublishAsync(app, device, Start.AddMinutes(10), """{"temperature":20}""");
        await PublishAsync(app, device, Start.AddMinutes(20), """{"temperature":22}""");

        app.Clock.SetUtcNow(Start.AddDays(31));
        await app.Logs.WaitForAsync(e => e.Message.StartsWith("Dropped raw Readings received before"), "raw Readings to be dropped");

        var history = await app.GetHistoryAsync(device.Id, "temperature", Start, Start.AddHours(1));
        Assert.Equal("hourly", history.Resolution);
        Assert.Equal([new HourView(Start, 20, 21, 22)], history.Hours);
    }

    [Fact]
    public async Task Readings_held_by_a_metric_conflict_never_appear_in_history()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        // Its own Metric key: every backend under test hears the retained announces of tests running alongside it.
        var key = "m_" + FakeDevice.NewId();
        await using var first = await app.AnnouncedDeviceAsync(TwoMetrics(key, "°C"));
        await app.WaitForMetricAsync(key);
        await using var device = await app.AnnouncedDeviceAsync(TwoMetrics(key, "C"));
        await app.WaitForConflictAsync(device.Id, key);

        // Humidity isn't held, so seeing it as the latest Reading shows the held Reading in the same message was stored.
        await PublishAsync(app, device, Start.AddMinutes(10), $$"""{"{{key}}":20,"humidity":40}""");
        Assert.Empty((await app.GetHistoryAsync(device.Id, key, Start, Start.AddHours(1))).Readings);

        (await app.ResolveConflictAsync(device.Id, key, "keep")).EnsureSuccessStatusCode();
        await PublishAsync(app, device, Start.AddMinutes(20), $$"""{"{{key}}":25}""");

        var raw = await app.GetHistoryAsync(device.Id, key, Start, Start.AddHours(1));
        Assert.Equal([25], raw.Readings.Select(r => r.Value.GetDouble()));
        var hourly = await app.GetHistoryAsync(device.Id, key, Start.AddDays(-7), Start.AddHours(1));
        Assert.Equal([new HourView(Start, 25, 25, 25)], hourly.Hours);
    }

    [Fact]
    public async Task History_is_not_found_for_an_unknown_device()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.GetHistoryResponseAsync(FakeDevice.NewId(), "temperature", Start, Start.AddHours(1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_range_that_ends_before_it_starts_is_rejected()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);

        var response = await app.GetHistoryResponseAsync(device.Id, "temperature", Start, Start.AddHours(-1));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string TwoMetrics(string key, string unit) => $$"""
        {"name":"Hall","sensors":[{"key":"dht11","metrics":[
          {"key":"{{key}}","name":"Temperature","unit":"{{unit}}","kind":"numeric","interval":30},
          {"key":"humidity","name":"Humidity","unit":"%","kind":"numeric","interval":30}]}]}
        """;

    // Received at the given time, and taken then by the Device's clock. The backend stamps a Reading when it takes the
    // message off the broker, so the clock must not move on until it has.
    private static async Task PublishAsync(HomestatApp app, FakeDevice device, DateTimeOffset at, string values)
    {
        app.Clock.SetUtcNow(at);
        await device.ReadingsAsync(Message(at, values));
        await app.WaitForLatestReadingsAsync(device.Id, r => r.Any(x => x.ReceivedAt == at));
    }
}
