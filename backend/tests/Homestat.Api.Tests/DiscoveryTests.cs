using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class DiscoveryTests(Infrastructure infra)
{
    [Fact]
    public async Task First_announce_creates_an_unassigned_device_with_its_sensors_and_metrics()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();

        await device.AnnounceAsync("""
            {
              "name": "Kitchen",
              "sensors": [
                {
                  "key": "dht11",
                  "metrics": [
                    { "key": "temperature", "name": "Temperature", "unit": "°C", "kind": "numeric", "interval": 30 },
                    { "key": "humidity", "name": "Humidity", "unit": "%", "kind": "numeric", "interval": 30 }
                  ]
                },
                {
                  "key": "mq2",
                  "metrics": [{ "key": "gas", "name": "Gas detected", "kind": "boolean", "interval": 60 }]
                }
              ]
            }
            """);

        var found = await app.WaitForDeviceAsync(device.Id);
        Assert.Equal("Kitchen", found.Name);
        Assert.Collection(found.Sensors,
            dht11 =>
            {
                Assert.Equal("dht11", dht11.Key);
                Assert.Equal(
                    [new SensorMetricView("temperature", "Temperature", "°C", "numeric", 30), new SensorMetricView("humidity", "Humidity", "%", "numeric", 30)],
                    dht11.Metrics);
            },
            mq2 =>
            {
                Assert.Equal("mq2", mq2.Key);
                Assert.Equal([new SensorMetricView("gas", "Gas detected", null, "boolean", 60)], mq2.Metrics);
            });
    }

    [Fact]
    public async Task A_later_announce_replaces_the_sensor_list()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = app.Device();
        await device.AnnounceAsync("""
            {"name":"Bathroom","sensors":[{"key":"dht11","metrics":[{"key":"humidity","name":"Humidity","unit":"%","kind":"numeric","interval":30}]}]}
            """);
        await app.WaitForDeviceAsync(device.Id);

        await device.AnnounceAsync("""
            {"name":"Bathroom","sensors":[{"key":"water","metrics":[{"key":"wetness","name":"Water detected","kind":"boolean","interval":60}]}]}
            """);

        var found = await app.WaitForDeviceAsync(device.Id, d => d.Sensors.Any(s => s.Key == "water"));
        var sensor = Assert.Single(found.Sensors);
        Assert.Equal([new SensorMetricView("wetness", "Water detected", null, "boolean", 60)], sensor.Metrics);
    }
}
