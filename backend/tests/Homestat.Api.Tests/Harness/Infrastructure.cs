using System.Net;
using System.Net.Sockets;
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

    private readonly PostgreSqlContainer _postgres;
    private readonly bool _ownsDatabase;
    private readonly IContainer _mosquitto;

    // Every test's database takes shared memory until the container stops, and the whole suite's need more than Docker's default 64 MB.
    public Infrastructure() : this(
        new PostgreSqlBuilder("timescale/timescaledb:latest-pg17")
            .WithLogger(NullLogger.Instance)
            .WithCreateParameterModifier(p => p.HostConfig!.ShmSize = 512 * 1024 * 1024)
            .Build(),
        ownsDatabase: true, brokerPort: null)
    {
    }

    // A broker that is stopped and started again must come back on the same port, as the backend under test can't follow it to another.
    private Infrastructure(PostgreSqlContainer postgres, bool ownsDatabase, int? brokerPort)
    {
        _postgres = postgres;
        _ownsDatabase = ownsDatabase;
        var mosquitto = new ContainerBuilder("eclipse-mosquitto:2")
            .WithLogger(NullLogger.Instance)
            .WithResourceMapping(DirectoryPath.Of(Path.Combine(AppContext.BaseDirectory, "mosquitto")), DirectoryPath.Of("/mosquitto/config/"))
            .WithEnvironment("MQTT_DEVICE_PASSWORD", DevicePassword)
            .WithEnvironment("MQTT_BACKEND_PASSWORD", BackendPassword)
            .WithEntrypoint("/bin/sh", "/mosquitto/config/entrypoint.sh")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(1883));
        _mosquitto = (brokerPort is { } port ? mosquitto.WithPortBinding(port, 1883) : mosquitto.WithPortBinding(1883, assignRandomHostPort: true)).Build();
    }

    /// <summary>
    /// A broker of the test's own on this database, for a test that stops the broker, which would break every other test
    /// on the shared one. Only the broker is started, so the suite running alongside doesn't slow for another database.
    /// </summary>
    public async Task<Infrastructure> WithOwnBrokerAsync()
    {
        int port;
        using (var free = new TcpListener(IPAddress.Loopback, 0))
        {
            free.Start();
            port = ((IPEndPoint)free.LocalEndpoint).Port;
        }
        var infra = new Infrastructure(_postgres, ownsDatabase: false, port);
        await infra.InitializeAsync();
        return infra;
    }

    public Task StopBrokerAsync() => _mosquitto.StopAsync();

    public Task StartBrokerAsync() => _mosquitto.StartAsync();

    public string MqttHost => _mosquitto.Hostname;
    public int MqttPort => _mosquitto.GetMappedPublicPort(1883);

    public async ValueTask InitializeAsync() =>
        await Task.WhenAll(_ownsDatabase ? _postgres.StartAsync() : Task.CompletedTask, _mosquitto.StartAsync());

    /// <param name="downloads">Reaches the backend under test, for a Device that downloads its update commands' URLs.</param>
    public FakeDevice Device(string? id = null, HttpClient? downloads = null) => new(id ?? FakeDevice.NewId(), MqttHost, MqttPort, DevicePassword, downloads);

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
        if (_ownsDatabase)
            await _postgres.DisposeAsync();
        await _mosquitto.DisposeAsync();
    }
}
