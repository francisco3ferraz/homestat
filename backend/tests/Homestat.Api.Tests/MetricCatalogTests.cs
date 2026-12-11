using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

// Every backend under test hears the retained announces of tests running alongside it, so each test defines its
// own Metric keys: a shared key like "temperature" would be defined by whichever Device the broker replayed first.
public sealed class MetricCatalogTests(Infrastructure infra)
{
    [Fact]
    public async Task The_first_announcement_of_a_metric_defines_it_and_later_ones_dont_change_it()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));

        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Air temp", "°C")));

        var metric = await app.WaitForMetricAsync(key);
        Assert.Equal(new MetricView(key, "Temperature", "Temperature", "°C", "numeric"), metric);
    }

    [Fact]
    public async Task The_admin_can_override_a_metrics_display_name_and_go_back_to_the_default()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var device = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var events = await app.OpenEventsAsync();

        (await app.RenameMetricAsync(key, "  Warmth ")).EnsureSuccessStatusCode();

        Assert.Equal(new MetricView(key, "Warmth", "Temperature", "°C", "numeric"), await app.WaitForMetricAsync(key));
        var changed = await events.WaitForAsync("metric-changed", e => e.As<MetricView>().Key == key);
        Assert.Equal("Warmth", changed.As<MetricView>().Name);

        (await app.RenameMetricAsync(key, "")).EnsureSuccessStatusCode();

        Assert.Equal("Temperature", (await app.WaitForMetricAsync(key)).Name);
    }

    [Fact]
    public async Task Renaming_an_unknown_metric_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);

        var response = await app.RenameMetricAsync(NewKey(), "Warmth");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Announcing_a_known_metric_with_a_different_unit_raises_a_conflict_for_that_device()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var events = await app.OpenEventsAsync();
        app.Clock.SetUtcNow(HomestatApp.Start.AddMinutes(1));

        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F")));

        var conflict = await app.WaitForConflictAsync(second.Id, key);
        Assert.Equal(new MetricConflictView(second.Id, key, "°F", "numeric", HomestatApp.Start.AddMinutes(1)), conflict);
        var raised = await events.WaitForAsync("metric-conflict-raised", second.Id);
        Assert.Equal(conflict, raised.As<MetricConflictView>());
        Assert.Equal("°C", (await app.WaitForMetricAsync(key)).Unit);
        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.DeviceId == first.Id);
    }

    [Fact]
    public async Task Announcing_a_known_metric_with_a_different_kind_raises_a_conflict()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Light", "lux")));
        await app.WaitForMetricAsync(key);

        await using var second = await app.AnnouncedDeviceAsync(Announce(Boolean(key, "Light")));

        var conflict = await app.WaitForConflictAsync(second.Id, key);
        Assert.Null(conflict.Unit);
        Assert.Equal("boolean", conflict.Kind);
    }

    [Fact]
    public async Task Readings_for_a_conflicting_metric_are_held_out_of_the_latest_readings_and_the_event_stream()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (key, other) = (NewKey(), NewKey());
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F"), Numeric(other, "Humidity", "%")));
        await app.WaitForConflictAsync(second.Id, key);
        await using var events = await app.OpenEventsAsync();

        await second.ReadingsAsync($$$"""{"ts":1796904000000,"values":{"{{{key}}}":70,"{{{other}}}":40}}""");

        var received = await events.WaitForAsync("readings-received", second.Id);
        Assert.Equal([other], received.As<List<ReadingView>>().Select(r => r.Metric));
        var latest = await app.WaitForLatestReadingsAsync(second.Id, r => r.Count > 0);
        Assert.Equal([other], latest.Select(r => r.Metric));
    }

    [Fact]
    public async Task Adopting_a_devices_unit_redefines_the_metric_releases_its_readings_and_raises_conflicts_for_devices_that_now_disagree()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F")));
        var conflict = await app.WaitForConflictAsync(second.Id, key);
        await using var events = await app.OpenEventsAsync();

        (await app.ResolveConflictAsync(second.Id, key, "adopt")).EnsureSuccessStatusCode();

        Assert.Equal("°F", (await app.WaitForMetricAsync(key)).Unit);
        Assert.Equal("°F", (await events.WaitForAsync("metric-changed", e => e.As<MetricView>().Key == key)).As<MetricView>().Unit);
        Assert.Equal(conflict, (await events.WaitForAsync("metric-conflict-resolved", second.Id)).As<MetricConflictView>());
        Assert.Equal("°C", (await events.WaitForAsync("metric-conflict-raised", first.Id)).As<MetricConflictView>().Unit);
        var conflicts = (await app.GetMetricConflictsAsync()).Where(c => c.Metric == key);
        Assert.Equal([first.Id], conflicts.Select(c => c.DeviceId));

        await second.ReadingsAsync($$$"""{"ts":1796904000000,"values":{"{{{key}}}":70}}""");

        var latest = await app.WaitForLatestReadingsAsync(second.Id, r => r.Count > 0);
        Assert.Equal(70, latest.Single().Value.GetDouble());
    }

    [Fact]
    public async Task Keeping_the_metrics_unit_accepts_the_devices_unit_as_the_same_so_it_stops_conflicting()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (key, other) = (NewKey(), NewKey());
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C"), Numeric(other, "Humidity", "%")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "C")));
        await app.WaitForConflictAsync(second.Id, key);
        await using var events = await app.OpenEventsAsync();

        (await app.ResolveConflictAsync(second.Id, key, "keep")).EnsureSuccessStatusCode();

        await events.WaitForAsync("metric-conflict-resolved", second.Id);
        Assert.Equal("°C", (await app.WaitForMetricAsync(key)).Unit);
        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.Metric == key);

        // Announcing the accepted unit again, as on every reconnect, raises nothing; the second Metric shows the announce was handled.
        await second.AnnounceAsync(Announce(Numeric(key, "Temperature", "C"), Numeric(other, "Humidity", "per cent")));
        await app.WaitForConflictAsync(second.Id, other);
        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.Metric == key);

        await second.ReadingsAsync($$$"""{"ts":1796904000000,"values":{"{{{key}}}":21}}""");
        await app.WaitForLatestReadingsAsync(second.Id, r => r.Count > 0);
    }

    [Theory]
    [InlineData("keep")]
    [InlineData("adopt")]
    public async Task A_conflict_over_kind_cant_be_resolved_because_a_metric_never_changes_kind(string resolution)
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Light", "lux")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Boolean(key, "Light")));
        await app.WaitForConflictAsync(second.Id, key);

        var response = await app.ResolveConflictAsync(second.Id, key, resolution);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("numeric", (await app.WaitForMetricAsync(key)).Kind);
        await app.WaitForConflictAsync(second.Id, key);
    }

    [Fact]
    public async Task Resolving_a_conflict_that_isnt_open_is_not_found()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var device = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);

        var response = await app.ResolveConflictAsync(device.Id, key, "adopt");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_conflict_clears_when_the_device_announces_the_metrics_unit_again()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F")));
        var conflict = await app.WaitForConflictAsync(second.Id, key);
        await using var events = await app.OpenEventsAsync();

        await second.AnnounceAsync(Announce(Numeric(key, "Temperature", "°C")));

        Assert.Equal(conflict, (await events.WaitForAsync("metric-conflict-resolved", second.Id)).As<MetricConflictView>());
        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.DeviceId == second.Id);
    }

    [Fact]
    public async Task A_conflict_clears_when_the_device_stops_announcing_the_metric()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var (key, other) = (NewKey(), NewKey());
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F")));
        await app.WaitForConflictAsync(second.Id, key);
        await using var events = await app.OpenEventsAsync();

        await second.AnnounceAsync(Announce(Numeric(other, "Humidity", "%")));

        await events.WaitForAsync("metric-conflict-resolved", second.Id);
        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.DeviceId == second.Id);
    }

    [Fact]
    public async Task Forgetting_a_device_drops_its_conflicts()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°F")));
        await app.WaitForConflictAsync(second.Id, key);

        (await app.ForgetDeviceAsync(second.Id)).EnsureSuccessStatusCode();

        Assert.DoesNotContain(await app.GetMetricConflictsAsync(), c => c.DeviceId == second.Id);
    }

    [Fact]
    public async Task Renaming_a_metric_to_the_name_it_already_has_announces_nothing()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var device = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var events = await app.OpenEventsAsync();

        (await app.RenameMetricAsync(key, "Temperature")).EnsureSuccessStatusCode();
        (await app.RenameMetricAsync(key, "Warmth")).EnsureSuccessStatusCode();

        await events.WaitForAsync("metric-changed", e => e.As<MetricView>().Name == "Warmth");
        Assert.Equal(["Warmth"], events.Received.Where(e => e.Type == "metric-changed").Select(e => e.As<MetricView>()).Where(m => m.Key == key).Select(m => m.Name));
    }

    [Fact]
    public async Task A_devices_latest_reading_from_before_its_conflict_is_hidden_while_the_conflict_is_open()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        var key = NewKey();
        await using var first = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await app.WaitForMetricAsync(key);
        await using var second = await app.AnnouncedDeviceAsync(Announce(Numeric(key, "Temperature", "°C")));
        await second.ReadingsAsync($$$"""{"ts":1796904000000,"values":{"{{{key}}}":21}}""");
        await app.WaitForLatestReadingsAsync(second.Id, r => r.Count == 1);

        await second.AnnounceAsync(Announce(Numeric(key, "Temperature", "°F")));
        await app.WaitForConflictAsync(second.Id, key);

        Assert.DoesNotContain(await app.GetLatestReadingsAsync(), r => r.DeviceId == second.Id);
    }

    private static string NewKey() => "m_" + FakeDevice.NewId();

    private static string Numeric(string key, string name, string unit) =>
        $$"""{"key":"{{key}}","name":"{{name}}","unit":"{{unit}}","kind":"numeric","interval":30}""";

    private static string Boolean(string key, string name) =>
        $$"""{"key":"{{key}}","name":"{{name}}","kind":"boolean","interval":60}""";

    private static string Announce(params string[] metrics) =>
        $$"""{"name":"Hall","sensors":[{"key":"dht11","metrics":[{{string.Join(",", metrics)}}]}]}""";
}
