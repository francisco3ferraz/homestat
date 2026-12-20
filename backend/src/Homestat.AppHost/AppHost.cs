var builder = DistributedApplication.CreateBuilder(args);

var devicePassword = builder.AddParameter("mqtt-device-password", "homestat-device", secret: true);
var backendPassword = builder.AddParameter("mqtt-backend-password", "homestat-backend", secret: true);
var adminPassword = builder.AddParameter("admin-password", "homestat-admin", secret: true);

var mosquitto = builder.AddContainer("mosquitto", "eclipse-mosquitto", "2")
    .WithBindMount("../../../deploy/mosquitto", "/mosquitto/config", isReadOnly: true)
    .WithEntrypoint("/bin/sh")
    .WithArgs("/mosquitto/config/entrypoint.sh")
    .WithEnvironment("MQTT_DEVICE_PASSWORD", devicePassword)
    .WithEnvironment("MQTT_BACKEND_PASSWORD", backendPassword)
    .WithEndpoint(targetPort: 1883, name: "mqtt", scheme: "tcp");
var mqtt = mosquitto.GetEndpoint("mqtt");

var database = builder.AddPostgres("timescaledb")
    .WithImage("timescale/timescaledb", "latest-pg17")
    .WithDataVolume()
    .AddDatabase("homestat");

var api = builder.AddDotnetProject("api", "../Homestat.Api/Homestat.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WaitFor(mosquitto)
    .WithEnvironment("Mqtt__Host", mqtt.Property(EndpointProperty.Host))
    .WithEnvironment("Mqtt__Port", mqtt.Property(EndpointProperty.Port))
    .WithEnvironment("Mqtt__Username", "backend")
    .WithEnvironment("Mqtt__Password", backendPassword)
    .WithEnvironment("Admin__Password", adminPassword)
    .WithEnvironment("Home__Timezone", "Europe/Lisbon")
    .WithHttpHealthCheck("/health")
    .WithEndpoint("http", endpoint => endpoint.Port = 5296);

builder.AddViteApp("dashboard", "../../../dashboard")
    .WithEndpoint("http", endpoint => endpoint.Port = 5297)
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WaitFor(api);

builder.AddExecutable("simulator", "go", "../../../simulator", "run", "./cmd/simulator")
    .WithEnvironment("SIM_BROKER_URL", ReferenceExpression.Create($"tcp://{mqtt.Property(EndpointProperty.Host)}:{mqtt.Property(EndpointProperty.Port)}"))
    .WithEnvironment("SIM_DEVICE_USERNAME", "device")
    .WithEnvironment("SIM_DEVICE_PASSWORD", devicePassword)
    .WaitFor(mosquitto);

builder.Build().Run();
