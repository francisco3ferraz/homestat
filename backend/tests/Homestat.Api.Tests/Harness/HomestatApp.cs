using System.Net.Http.Json;
using System.Text.Json;
using Homestat.Api.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Time.Testing;

namespace Homestat.Api.Tests.Harness;

// The backend as a black box: tests drive it over MQTT and read it over REST.
// The clock is swapped for a controllable one, Notifications go to a recording fake (or to a stand-in CallMeBot), and logs are recorded so a test
// can see that a message was dropped.
public sealed class HomestatApp : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public const string AdminUsername = "admin";
    public const string AdminPassword = "test-admin-password";

    /// <summary>The backend's address as Devices see it, which update commands point them at.</summary>
    public const string DownloadBaseUrl = "http://homestat.test:8080";

    /// <summary>The home's timezone: UTC in winter, an hour ahead of it in summer.</summary>
    public const string Timezone = "Europe/Lisbon";

    public static readonly TimeSpan RolloutPassAfter = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RolloutFailAfter = TimeSpan.FromMinutes(20);

    private readonly Infrastructure _infra;
    private readonly string _connectionString;
    private readonly FakeCallMeBot? _callMeBot;
    private readonly string? _unset;
    private readonly string _timezone;
    private HttpClient? _downloads;

    public FakeTimeProvider Clock { get; }
    public LogRecorder Logs { get; } = new();
    public FakeNotifier Notifier { get; } = new();
    /// <summary>A client logged in as the admin.</summary>
    public HttpClient Api { get; private set; } = null!;

    private HomestatApp(
        Infrastructure infra, string connectionString, FakeCallMeBot? callMeBot = null, string? unset = null, string timezone = Timezone, DateTimeOffset? at = null)
    {
        _infra = infra;
        _connectionString = connectionString;
        _callMeBot = callMeBot;
        _unset = unset;
        _timezone = timezone;
        Clock = new FakeTimeProvider(at ?? Start);
    }

    /// <param name="callMeBot">Send Notifications through the real CallMeBot adapter to this stand-in, instead of to <see cref="Notifier"/>.</param>
    /// <param name="unset">A setting the backend is started without, such as "Firmware:DownloadBaseUrl".</param>
    public static async Task<HomestatApp> StartAsync(
        Infrastructure infra, FakeCallMeBot? callMeBot = null, string? unset = null, string timezone = Timezone)
    {
        var app = new HomestatApp(infra, await infra.CreateDatabaseAsync(), callMeBot, unset, timezone);
        await app.ConnectAsync();
        return app;
    }

    /// <summary>A backend started on a database an older version left behind, which it migrates as it starts.</summary>
    /// <param name="from">The last migration the older version had, such as "0019_rollout_failures.sql".</param>
    /// <param name="rows">SQL that fills in the older schema.</param>
    public static async Task<HomestatApp> StartUpgradedAsync(Infrastructure infra, string from, string rows)
    {
        var app = new HomestatApp(infra, await infra.CreateDatabaseAsync(from, rows));
        await app.ConnectAsync();
        return app;
    }

    // A new backend on the same database, as after a restart: the broker replays its retained messages to it.
    // whileDown runs between stopping the old backend and starting the new one, whose clock starts at `at`
    // (by default HomestatApp.Start, like any new backend's).
    public async Task<HomestatApp> RestartAsync(Func<Task>? whileDown = null, DateTimeOffset? at = null)
    {
        await StopAsync();
        if (whileDown is not null)
            await whileDown();
        var app = new HomestatApp(_infra, _connectionString, _callMeBot, at: at);
        await app.ConnectAsync();
        return app;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:homestat", _connectionString);
        builder.UseSetting("Mqtt:Host", _infra.MqttHost);
        builder.UseSetting("Mqtt:Port", _infra.MqttPort.ToString());
        builder.UseSetting("Mqtt:Username", "backend");
        builder.UseSetting("Mqtt:Password", Infrastructure.BackendPassword);
        builder.UseSetting("Admin:Password", AdminPassword);
        builder.UseSetting("Mqtt:ClientId", "homestat-test-" + Guid.NewGuid().ToString("N"));
        if (_callMeBot is not null)
            builder.UseSetting("Notifier:Channel", "callmebot");
        // A test never reaches the real CallMeBot: without a stand-in, the CallMeBot channel gets a port nothing listens on.
        builder.UseSetting("Notifier:CallMeBotUrl", _callMeBot?.Url ?? "http://127.0.0.1:9/whatsapp.php");
        builder.UseSetting("Firmware:DownloadBaseUrl", DownloadBaseUrl);
        builder.UseSetting("Firmware:RolloutPassAfter", RolloutPassAfter.ToString());
        builder.UseSetting("Firmware:RolloutFailAfter", RolloutFailAfter.ToString());
        builder.UseSetting("Home:Timezone", _timezone);
        if (_unset is not null)
            builder.UseSetting(_unset, null);
        // Every test starts a backend, and their start-up logs would bury a failed test's message. LogRecorder still gets them all.
        // So would the warning that there is no built dashboard to serve.
        builder.ConfigureLogging(logging => logging
            .AddFilter<ConsoleLoggerProvider>(null, LogLevel.Warning)
            .AddFilter<ConsoleLoggerProvider>("Microsoft.AspNetCore.StaticFiles", LogLevel.Error));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ILoggerProvider>(Logs);
            if (_callMeBot is null)
                services.AddSingleton<INotifier>(Notifier);
        });
    }

    // Over HTTPS, as the dashboard is reached: the session cookie is only ever sent over HTTPS.
    /// <summary>A client of its own, not logged in, that keeps the cookies it is given.</summary>
    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public static Task<HttpResponseMessage> LogInAsync(HttpClient client, string username = AdminUsername, string password = AdminPassword) =>
        client.PostAsJsonAsync("/api/login", new { username, password });

    private async Task ConnectAsync()
    {
        Api = NewClient();
        await WaitUntilHealthyAsync();
        (await LogInAsync(Api)).EnsureSuccessStatusCode();
    }

    // Pass an ID to reconnect as a Device seen before, as a rebooted Device does. It downloads from this backend
    // without logging in, as a Device does: the test server answers whatever host an update command's URL names.
    public FakeDevice Device(string? id = null) => _infra.Device(id, _downloads ??= CreateClient());

    // The Metric Catalog defines a new Metric just after the Device is discovered, so this waits for both: a test can make
    // rules on the Metrics, or announce them differently from another Device, as soon as it returns.
    public async Task<FakeDevice> AnnouncedDeviceAsync(string announce)
    {
        var device = Device();
        await device.AnnounceAsync(announce);
        await WaitForDeviceAsync(device.Id);
        using var parsed = JsonDocument.Parse(announce);
        foreach (var sensor in parsed.RootElement.GetProperty("sensors").EnumerateArray())
            foreach (var metric in sensor.GetProperty("metrics").EnumerateArray())
                await WaitForMetricAsync(metric.GetProperty("key").GetString()!);
        return device;
    }

    public async Task<List<DeviceView>> GetDevicesAsync() =>
        (await Api.GetFromJsonAsync<List<DeviceView>>("/api/devices"))!;

    public async Task<DeviceView?> GetDeviceAsync(string id) =>
        (await GetDevicesAsync()).SingleOrDefault(d => d.Id == id);

    public Task<DeviceView> WaitForDeviceAsync(string id, Func<DeviceView, bool>? until = null)
    {
        DeviceView? last = null;
        return Eventually.Get(async () =>
        {
            var device = last = await GetDeviceAsync(id);
            return device is not null && (until is null || until(device)) ? device : null;
        }, $"device {id}", () => $"{last} at {Clock.GetUtcNow():O}");
    }

    public async Task<List<RoomView>> GetRoomsAsync() =>
        (await Api.GetFromJsonAsync<List<RoomView>>("/api/rooms"))!;

    public async Task<RoomView> CreateRoomAsync(string name)
    {
        var response = await PostRoomAsync(name);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RoomView>())!;
    }

    public Task<HttpResponseMessage> PostRoomAsync(string name) => Api.PostAsJsonAsync("/api/rooms", new { name });

    public Task<HttpResponseMessage> RenameRoomAsync(Guid id, string name) => Api.PutAsJsonAsync($"/api/rooms/{id}", new { name });

    public Task<HttpResponseMessage> DeleteRoomAsync(Guid id) => Api.DeleteAsync($"/api/rooms/{id}");

    public Task<HttpResponseMessage> SetRoomSubscribersAsync(Guid id, params Guid[] personIds) =>
        Api.PutAsJsonAsync($"/api/rooms/{id}/subscribers", new { personIds });

    public Task<HttpResponseMessage> PlaceDeviceAsync(string id, Guid roomId) => Api.PutAsJsonAsync($"/api/devices/{id}/room", new { roomId });

    public Task<HttpResponseMessage> UnplaceDeviceAsync(string id) => Api.DeleteAsync($"/api/devices/{id}/room");

    public Task<HttpResponseMessage> RenameDeviceAsync(string id, string? name) => Api.PutAsJsonAsync($"/api/devices/{id}/name", new { name });

    public Task<HttpResponseMessage> ForgetDeviceAsync(string id) => Api.DeleteAsync($"/api/devices/{id}");

    // The backend takes a Device quiet for 2 minutes to be offline, so a test that moves the clock further while a Device
    // must stay online moves it with this, the Device sending Readings each minute as a real one does every 30 s.
    /// <summary>Moves the clock on to <paramref name="until"/> a minute at a time, the Device publishing <paramref name="values"/> at each step.</summary>
    public async Task TalkUntilAsync(FakeDevice device, string values, DateTimeOffset until)
    {
        while (Clock.GetUtcNow() < until)
        {
            var next = Clock.GetUtcNow().AddMinutes(1);
            await PublishReadingsAsync(device, next < until ? next : until, values);
        }
    }

    // The backend stamps a Reading's receive time when it takes the message off the broker, not when the test publishes
    // it, so moving the clock again before the Reading is stored races. This waits on the latest Readings, which only
    // show a discovered Device's Readings that aren't held: to publish a held Reading, add a Metric that isn't held to
    // the same message.
    /// <summary>Publishes Readings the backend receives at <paramref name="at"/>, taken then by the Device's clock, and waits until they are stored.</summary>
    public async Task PublishReadingsAsync(FakeDevice device, DateTimeOffset at, string values)
    {
        Clock.SetUtcNow(at);
        await device.ReadingsAsync(at, values);
        await WaitForLatestReadingsAsync(device.Id, r => r.Any(x => x.ReceivedAt == at));
    }

    public async Task<List<ReadingView>> GetLatestReadingsAsync() =>
        (await Api.GetFromJsonAsync<List<ReadingView>>("/api/readings/latest"))!;

    public Task<List<ReadingView>> WaitForLatestReadingsAsync(string deviceId, Func<List<ReadingView>, bool> until)
    {
        List<ReadingView> last = [];
        return Eventually.Get(async () =>
            {
                var readings = last = (await GetLatestReadingsAsync()).Where(r => r.DeviceId == deviceId).ToList();
                return until(readings) ? readings : null;
            }, $"the latest Readings of device {deviceId}",
            () => $"[{string.Join(", ", last.Select(r => $"{r.Metric} received {r.ReceivedAt:O}"))}] at {Clock.GetUtcNow():O}");
    }

    public Task<HttpResponseMessage> GetHistoryResponseAsync(string deviceId, string metric, DateTimeOffset from, DateTimeOffset to) =>
        Api.GetAsync($"/api/readings/history?device={deviceId}&metric={metric}&from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}");

    public async Task<HistoryView> GetHistoryAsync(string deviceId, string metric, DateTimeOffset from, DateTimeOffset to)
    {
        var response = await GetHistoryResponseAsync(deviceId, metric, from, to);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<HistoryView>())!;
    }

    public async Task<List<MetricView>> GetMetricsAsync() =>
        (await Api.GetFromJsonAsync<List<MetricView>>("/api/metrics"))!;

    public Task<MetricView> WaitForMetricAsync(string key, Func<MetricView, bool>? until = null) =>
        Eventually.Get(async () =>
        {
            var metric = (await GetMetricsAsync()).SingleOrDefault(m => m.Key == key);
            return metric is not null && (until is null || until(metric)) ? metric : null;
        }, $"metric {key}");

    public Task<HttpResponseMessage> GetComparisonOptionsResponseAsync(string metric) => Api.GetAsync($"/api/comparisons/options?metric={metric}");

    /// <summary>The Rooms the Admin is offered when comparing a Metric.</summary>
    public async Task<List<RoomView>> GetComparableRoomsAsync(string metric) => (await GetComparisonOptionsAsync(metric)).Rooms;

    public async Task<ComparisonOptionsView> GetComparisonOptionsAsync(string metric)
    {
        var response = await GetComparisonOptionsResponseAsync(metric);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ComparisonOptionsView>())!;
    }

    /// <param name="periods">Months such as "2026-12", Seasons such as "2026-winter" or years such as "2026".</param>
    public Task<HttpResponseMessage> GetComparisonResponseAsync(string metric, Guid[] roomIds, string[] periods) =>
        Api.GetAsync($"/api/comparisons?metric={metric}{string.Concat(roomIds.Select(id => $"&room={id}"))}{string.Concat(periods.Select(p => $"&period={p}"))}");

    public async Task<ComparisonView> GetComparisonAsync(string metric, Guid[] roomIds, string[] periods)
    {
        var response = await GetComparisonResponseAsync(metric, roomIds, periods);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ComparisonView>())!;
    }

    public Task<HttpResponseMessage> RenameMetricAsync(string key, string? name) => Api.PutAsJsonAsync($"/api/metrics/{key}/name", new { name });

    public async Task<List<MetricConflictView>> GetMetricConflictsAsync() =>
        (await Api.GetFromJsonAsync<List<MetricConflictView>>("/api/metric-conflicts"))!;

    public Task<MetricConflictView> WaitForConflictAsync(string deviceId, string metric) =>
        Eventually.Get(async () => (await GetMetricConflictsAsync()).SingleOrDefault(c => c.DeviceId == deviceId && c.Metric == metric),
            $"a conflict on metric {metric} for device {deviceId}");

    public Task<HttpResponseMessage> ResolveConflictAsync(string deviceId, string metric, string resolution) =>
        Api.PostAsJsonAsync($"/api/metric-conflicts/{deviceId}/{metric}/resolve", new { resolution });

    public async Task<List<PersonView>> GetPersonsAsync() =>
        (await Api.GetFromJsonAsync<List<PersonView>>("/api/persons"))!;

    /// <param name="person">The request body: name, phone, apiKey, isAdmin, roomIds.</param>
    public Task<HttpResponseMessage> PostPersonAsync(object person) => Api.PostAsJsonAsync("/api/persons", person);

    public async Task<PersonView> CreatePersonAsync(object person)
    {
        var response = await PostPersonAsync(person);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PersonView>())!;
    }

    public Task<HttpResponseMessage> EditPersonAsync(Guid id, object person) => Api.PutAsJsonAsync($"/api/persons/{id}", person);

    public Task<HttpResponseMessage> DeletePersonAsync(Guid id) => Api.DeleteAsync($"/api/persons/{id}");

    public async Task<List<AlertRuleView>> GetAlertRulesAsync() =>
        (await Api.GetFromJsonAsync<List<AlertRuleView>>("/api/alert-rules"))!;

    /// <param name="rule">The request body: metric, deviceId or allRooms and roomIds, condition, sustainSeconds, reminderSeconds.</param>
    public Task<HttpResponseMessage> PostAlertRuleAsync(object rule) => Api.PostAsJsonAsync("/api/alert-rules", rule);

    public async Task<AlertRuleView> CreateAlertRuleAsync(object rule)
    {
        var response = await PostAlertRuleAsync(rule);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AlertRuleView>())!;
    }

    public Task<HttpResponseMessage> EditAlertRuleAsync(Guid id, object rule) => Api.PutAsJsonAsync($"/api/alert-rules/{id}", rule);

    public Task<HttpResponseMessage> DeleteAlertRuleAsync(Guid id) => Api.DeleteAsync($"/api/alert-rules/{id}");

    public Task<HttpResponseMessage> EnableAlertRuleAsync(Guid id) => Api.PostAsync($"/api/alert-rules/{id}/enable", null);

    public Task<HttpResponseMessage> DisableAlertRuleAsync(Guid id) => Api.PostAsync($"/api/alert-rules/{id}/disable", null);

    public async Task<List<AlertView>> GetAlertsAsync() =>
        (await Api.GetFromJsonAsync<List<AlertView>>("/api/alerts"))!;

    public async Task<AlertView?> GetAlertAsync(Guid id)
    {
        var response = await Api.GetAsync($"/api/alerts/{id}");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<AlertView>();
    }

    public Task<HttpResponseMessage> SendTestNotificationAsync(Guid personId) => Api.PostAsync($"/api/persons/{personId}/test-notification", null);

    public async Task<List<NotificationView>> GetNotificationsAsync(string query = "") =>
        (await Api.GetFromJsonAsync<List<NotificationView>>($"/api/notifications{query}"))!;

    public async Task<SystemStatusView> GetStatusAsync() =>
        (await Api.GetFromJsonAsync<SystemStatusView>("/api/status"))!;

    public Task<HttpResponseMessage> UploadFirmwareReleaseAsync(byte[] image) =>
        Api.PostAsync("/api/firmware-releases", new ByteArrayContent(image) { Headers = { ContentType = new("application/octet-stream") } });

    public async Task<List<FirmwareReleaseView>> GetFirmwareReleasesAsync() =>
        (await Api.GetFromJsonAsync<List<FirmwareReleaseView>>("/api/firmware-releases"))!;

    public async Task<FirmwareReleaseView> UploadedFirmwareReleaseAsync(string version)
    {
        var response = await UploadFirmwareReleaseAsync(FirmwareImage.Build(version));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<FirmwareReleaseView>())!;
    }

    public async Task<FirmwareReleaseView> GetFirmwareReleaseAsync(Guid id) => (await GetFirmwareReleasesAsync()).Single(r => r.Id == id);

    public Task<FirmwareReleaseView> WaitForFirmwareReleaseAsync(Guid id, Func<FirmwareReleaseView, bool> until)
    {
        FirmwareReleaseView? last = null;
        return Eventually.Get(async () => (last = await GetFirmwareReleaseAsync(id)) is var release && until(release) ? release : null,
            $"firmware release {id}", () => $"{last} at {Clock.GetUtcNow():O}");
    }

    public Task<HttpResponseMessage> StartRolloutAsync(Guid releaseId, string testDeviceId) =>
        Api.PostAsJsonAsync($"/api/firmware-releases/{releaseId}/rollout", new { testDeviceId });

    public Task<HttpResponseMessage> UpdateDeviceAsync(string id) => Api.PostAsync($"/api/devices/{id}/update", null);

    public Task<HttpResponseMessage> UpdateOutdatedDevicesAsync() => Api.PostAsync("/api/devices/update-outdated", null);

    public Task<EventStream> OpenEventsAsync(string? lastEventId = null) => EventStream.OpenAsync(Api, lastEventId);

    private Task WaitUntilHealthyAsync() =>
        Eventually.Get(async () =>
        {
            var response = await Api.GetAsync("/health");
            return response.IsSuccessStatusCode ? response : null;
        }, "a healthy backend");

    private async Task StopAsync()
    {
        Api.Dispose();
        _downloads?.Dispose();
        await base.DisposeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await StopAsync();
        await _infra.DropDatabaseAsync(_connectionString);
    }
}

public record SessionView(string Username);

public record DeviceView(
    string Id, string? Name, Guid? RoomId, bool Online, DateTimeOffset? LastSeenAt, string? Firmware, bool Outdated, List<SensorView> Sensors);

public record RoomView(Guid Id, string Name);

public record SensorView(string Key, List<SensorMetricView> Metrics);

public record ReadingView(string DeviceId, string Metric, JsonElement Value, DateTimeOffset Time, DateTimeOffset ReceivedAt);

public record SensorMetricView(string Key, string Name, string? Unit, string Kind, int IntervalSeconds);

public record MetricView(string Key, string Name, string DefaultName, string? Unit, string Kind);

public record MetricConflictView(string DeviceId, string Metric, string? Unit, string Kind, DateTimeOffset RaisedAt);

public record HistoryView(string Resolution, List<ReadingView> Readings, List<HourView> Hours);

public record HourView(DateTimeOffset Hour, double Min, double Avg, double Max);

public record ComparisonOptionsView(List<RoomView> Rooms, List<PeriodOptionView> Months, List<PeriodOptionView> Seasons, List<PeriodOptionView> Years);

public record PeriodOptionView(string Period, bool HasReadingsBeforeToday);

public record ComparisonView(int? FirstDays, List<RoomComparisonView> Rooms);

public record RoomComparisonView(RoomView Room, List<PeriodView> Periods);

public record PeriodView(
    string Period, int Days, int DaysWithReadings, double? Average, double? Min, double? Max, double? Difference,
    int Length, int Completed, List<PointView> Points);

public record PointView(int Position, double Average);

public record PersonView(Guid Id, string Name, string Phone, string ApiKeyHint, bool IsAdmin, List<Guid> RoomIds);

public record NotificationView(
    Guid Id, Guid? PersonId, string PersonName, string Subject, string Text, string Status, int Attempts, string? LastError,
    DateTimeOffset QueuedAt, DateTimeOffset? NextAttemptAt, DateTimeOffset? SentAt, Guid? AlertId, string? DeviceId);

public record SystemStatusView(BrokerView Broker, DatabaseView Database, NotificationQueueView Notifications, BackendView Backend);

public record BrokerView(bool Connected, DateTimeOffset Since);

public record DatabaseView(bool Connected);

public record NotificationQueueView(int Queued, int Retrying, int FailedLast24Hours, DateTimeOffset? LastDeliveredAt);

public record BackendView(string Version, DateTimeOffset StartedAt);

public record FirmwareReleaseView(Guid Id, string Version, string Sha256, DateTimeOffset UploadedAt, string State, bool Current, RolloutView? Rollout);

public record RolloutView(
    string TestDeviceId, DateTimeOffset StartedAt, DateTimeOffset? OnReleaseSince, DateTimeOffset? PassedAt,
    DateTimeOffset? FailedAt = null, string? WentBackTo = null);

public record ProblemView(string Detail);

public record ConditionView(string Operator, double? Threshold, double? Min, double? Max);

public record AlertRuleView(
    Guid Id, string Metric, string? DeviceId, bool AllRooms, List<Guid> RoomIds, ConditionView Condition, int SustainSeconds, int? ReminderSeconds, bool Enabled);

public record AlertView(
    Guid Id, Guid RuleId, string DeviceId, Guid? RoomId, string Metric, ConditionView Condition, string Status, JsonElement Value,
    DateTimeOffset StartedAt, DateTimeOffset? FiredAt, DateTimeOffset? ResolvedAt, string? ResolveReason);
