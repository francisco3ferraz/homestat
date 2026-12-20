using Dapper;
using Npgsql;

namespace Homestat.Api.Devices;

/// <summary>A Device as a Notification's text names it.</summary>
/// <param name="Device">The Device's name.</param>
/// <param name="Room">The Device's Room; null for an Unassigned Device.</param>
public sealed record NotifiedDevice(string Device, string? Room)
{
    public string Describe() => Room is null ? $"the Unassigned Device {Device}" : $"{Device} in {Room}";

    public static Task<NotifiedDevice> QueryAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string id) =>
        conn.QuerySingleAsync<NotifiedDevice>("""
            select coalesce(d.friendly_name, d.announced_name, d.id) as Device, r.name as Room
            from devices d left join rooms r on r.id = d.room_id
            where d.id = @id
            """, new { id }, tx);
}
