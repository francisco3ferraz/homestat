using System.Reflection;
using System.Text.Json.Serialization;
using Homestat.Api.Devices;
using Homestat.Api.Ingestion;
using Homestat.Api.Rooms;
using Homestat.Api.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddNpgsqlDataSource("homestat");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddOpenApi(o => o.AddDocumentTransformer((doc, _, _) =>
{
    doc.Info.Title = "Homestat API";
    return Task.CompletedTask;
}));
builder.Services.AddSingleton<DeviceRegistry>();
builder.Services.AddSingleton<RoomRegistry>();

// The build starts the app to write openapi.json, with no database or broker to talk to.
var generatingOpenApi = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
if (!generatingOpenApi)
{
    builder.Services.AddHostedService<DatabaseMigrator>();
    builder.AddMqttIngestion();
}

var app = builder.Build();

app.MapOpenApi();
app.MapDefaultEndpoints();
app.MapDeviceEndpoints();
app.MapRoomEndpoints();

// The built dashboard is copied into wwwroot; every other path is one of its client-side routes.
app.UseStaticFiles();
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();
