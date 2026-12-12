using System.Reflection;
using System.Text.Json.Serialization;
using Homestat.Api.Alerts;
using Homestat.Api.Devices;
using Homestat.Api.Ingestion;
using Homestat.Api.Live;
using Homestat.Api.Metrics;
using Homestat.Api.Notifications;
using Homestat.Api.Persons;
using Homestat.Api.Readings;
using Homestat.Api.Rooms;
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
builder.Services.AddSingleton<LiveEvents>();
builder.Services.AddSingleton<AlertRuleStore>();
builder.Services.AddSingleton<AlertService>();
builder.Services.AddSingleton<PersonRegistry>();
builder.Services.AddSingleton<NotificationQueue>();
builder.AddNotifier();

// The build starts the app to write openapi.json, with no database or broker to talk to.
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
if (!generatingOpenApi)
{
    builder.Services.AddHostedService<DatabaseMigrator>();
    builder.Services.AddHostedService<ReadingRetention>();
    builder.Services.AddHostedService<AlertTicker>();
    builder.Services.AddHostedService<PresenceMonitor>();
    builder.Services.AddHostedService<NotificationDispatcher>();
    builder.AddMqttIngestion();
}

var app = builder.Build();

app.MapOpenApi();
app.MapDefaultEndpoints();
app.MapDeviceEndpoints();
app.MapRoomEndpoints();
app.MapPersonEndpoints();
app.MapNotificationEndpoints();
app.MapMetricEndpoints();
app.MapReadingEndpoints();
app.MapAlertRuleEndpoints();
app.MapAlertEndpoints();
app.MapLiveEventEndpoints();

// The built dashboard is copied into wwwroot; every other path is one of its client-side routes.
app.UseStaticFiles();
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
