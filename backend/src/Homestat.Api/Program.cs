using System.Reflection;
using System.Text.Json.Serialization;
using Homestat.Api.Access;
using Homestat.Api.Alerts;
using Homestat.Api.Comparisons;
using Homestat.Api.Devices;
using Homestat.Api.Firmware;
using Homestat.Api.Ingestion;
using Homestat.Api.Live;
using Homestat.Api.Metrics;
using Homestat.Api.Notifications;
using Homestat.Api.Persons;
using Homestat.Api.Readings;
using Homestat.Api.Rooms;
using Homestat.Api.Status;
using Homestat.Api.Storage;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("homestat");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddOpenApi(o =>
{
    o.AddDocumentTransformer((doc, _, _) =>
    {
        doc.Info.Title = "Homestat API";
        return Task.CompletedTask;
    });
    // A Reading's value, and the one behind an Alert, are typed object so they serialize as whichever they hold; the document says which those are.
    o.AddSchemaTransformer((schema, context, _) =>
    {
        if (context.JsonPropertyInfo is { Name: "value" } property && (property.DeclaringType == typeof(Reading) || property.DeclaringType == typeof(Alert)))
            schema.Type = JsonSchemaType.Number | JsonSchemaType.Boolean;
        return Task.CompletedTask;
    });
});
builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<MetricCatalog>();
builder.Services.AddSingleton<ReadingStore>();
builder.Services.AddSingleton<ComparisonStore>();
builder.Services.AddSingleton<LiveEvents>();
builder.Services.AddSingleton<AlertRuleStore>();
builder.Services.AddSingleton<AlertService>();
builder.Services.AddSingleton<PersonRegistry>();
builder.Services.AddSingleton<NotificationQueue>();
builder.Services.AddSingleton<SystemStatusMonitor>();
builder.Services.AddSingleton<FirmwareReleaseStore>();
builder.Services.AddSingleton<Rollouts>();
builder.AddNotifier();

// The build starts the app to write openapi.json, with no database or broker to talk to.
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
builder.AddAdminLogin(requireCredential: !generatingOpenApi);
if (!generatingOpenApi)
{
    builder.Services.AddSingleton(RolloutSettings.Read(builder.Configuration));
    builder.Services.AddSingleton(HomeTimezone.Read(builder.Configuration));
    builder.Services.AddHostedService<DatabaseMigrator>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<SystemStatusMonitor>());
    builder.Services.AddHostedService<ReadingRetention>();
    builder.Services.AddHostedService<AlertTicker>();
    builder.Services.AddHostedService<PresenceMonitor>();
    builder.Services.AddHostedService<NotificationDispatcher>();
    builder.Services.AddHostedService<RolloutMonitor>();
    builder.AddMqttIngestion();
}

var app = builder.Build();

// The built dashboard is copied into wwwroot. Its files come before the login, which would otherwise refuse them to a
// browser that has yet to log in.
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.MapDefaultEndpoints();
app.MapAdminLoginEndpoints();
app.MapDeviceEndpoints();
app.MapRoomEndpoints();
app.MapPersonEndpoints();
app.MapNotificationEndpoints();
app.MapMetricEndpoints();
app.MapReadingEndpoints();
app.MapComparisonEndpoints();
app.MapAlertRuleEndpoints();
app.MapAlertEndpoints();
app.MapStatusEndpoints();
app.MapFirmwareReleaseEndpoints();
app.MapLiveEventEndpoints();

// Every other path is one of the dashboard's client-side routes.
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
