using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Homestat.Api.Tests.Harness.Infrastructure))]

namespace Homestat.Api.Tests.Harness;

// The real broker (with the repo's Mosquitto config and ACL) and the real database,
// shared by every test. Each test's app gets its own database.
// Every backend under test receives every test's Devices, including retained messages
// from tests still running (a FakeDevice deletes its own when disposed), so assertions on the event stream or the Device list pick out the
// test's own Device by ID (EventStream.About, WaitForDeviceAsync).
public sealed class Infrastructure : IAsyncLifetime
{
    public const string DevicePassword = "test-device-password";
    public const string BackendPassword = "test-backend-password";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("timescale/timescaledb:latest-pg17")
        .WithLogger(NullLogger.Instance)
        .Build();

    private readonly IContainer _mosquitto = new ContainerBuilder("eclipse-mosquitto:2")
        .WithLogger(NullLogger.Instance)
        .WithResourceMapping(DirectoryPath.Of(Path.Combine(AppContext.BaseDirectory, "mosquitto")), DirectoryPath.Of("/mosquitto/config/"))
        .WithEnvironment("MQTT_DEVICE_PASSWORD", DevicePassword)
        .WithEnvironment("MQTT_BACKEND_PASSWORD", BackendPassword)
        .WithEntrypoint("/bin/sh", "/mosquitto/config/entrypoint.sh")
        .WithPortBinding(1883, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(1883))
        .Build();

    public string MqttHost => _mosquitto.Hostname;
    public int MqttPort => _mosquitto.GetMappedPublicPort(1883);

    public async ValueTask InitializeAsync() =>
        await Task.WhenAll(_postgres.StartAsync(), _mosquitto.StartAsync());

    public FakeDevice Device(string? id = null) => new(id ?? FakeDevice.NewId(), MqttHost, MqttPort, DevicePassword);

    public async Task<string> CreateDatabaseAsync()
    {
        var name = "homestat_" + Guid.NewGuid().ToString("N");
        await using (var conn = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"create database {name}", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        return new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = name }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await _mosquitto.DisposeAsync();
    }
}
