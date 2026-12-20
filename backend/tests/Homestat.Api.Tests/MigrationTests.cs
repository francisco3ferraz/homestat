using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

public sealed class MigrationTests(Infrastructure infra)
{
    [Fact]
    public async Task Readings_from_before_placements_were_recorded_count_for_the_room_their_device_was_in_then()
    {
        await using var app = await HomestatApp.StartUpgradedAsync(infra, from: "0019_rollout_failures.sql", rows: """
            insert into rooms (id, name) values ('11111111-1111-1111-1111-111111111111', 'Kitchen');
            insert into metrics (key, announced_name, unit, kind) values ('temperature', 'Temperature', '°C', 'numeric');
            insert into devices (id, announced_name, discovered_at, room_id) values
                ('placed', 'Thermometer', '2026-11-20T08:00:00Z', '11111111-1111-1111-1111-111111111111'),
                ('unassigned', 'Thermometer', '2026-11-20T08:00:00Z', null);
            insert into readings (device_id, metric, time, received_at, numeric_value) values
                ('placed', 'temperature', '2026-11-20T09:10:00Z', '2026-11-20T09:10:00Z', 21),
                ('unassigned', 'temperature', '2026-11-20T09:10:00Z', '2026-11-20T09:10:00Z', 19);
            """);
        var kitchen = new RoomView(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Kitchen");
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));

        // Neither Device's earlier Readings follow it into a Room it is placed in later.
        var office = await app.CreateRoomAsync("Office");
        (await app.PlaceDeviceAsync("placed", office.Id)).EnsureSuccessStatusCode();
        (await app.PlaceDeviceAsync("unassigned", office.Id)).EnsureSuccessStatusCode();
        Assert.Equal([kitchen], await app.GetComparableRoomsAsync("temperature"));
    }
}
