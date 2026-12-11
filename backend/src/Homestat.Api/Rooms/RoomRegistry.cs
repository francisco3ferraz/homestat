using Dapper;
using Homestat.Api.Alerts;
using Homestat.Api.Devices;
using Npgsql;

namespace Homestat.Api.Rooms;

public sealed class RoomRegistry(NpgsqlDataSource db, DeviceRegistry devices, AlertService alerts)
{
    public async Task<IReadOnlyList<Room>> ListAsync()
    {
        await using var conn = await db.OpenConnectionAsync();
        return (await conn.QueryAsync<Room>("select id, name from rooms order by lower(name), id")).ToList();
    }

    /// <returns>The new Room, or null when another Room already has that name.</returns>
    public async Task<Room?> CreateAsync(string name)
    {
        await using var conn = await db.OpenConnectionAsync();
        try
        {
            return await conn.QuerySingleAsync<Room>("insert into rooms (name) values (@name) returning id, name", new { name });
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return null;
        }
    }

    public async Task<RenameResult> RenameAsync(Guid id, string name)
    {
        await using var conn = await db.OpenConnectionAsync();
        try
        {
            var room = await conn.QuerySingleOrDefaultAsync<Room>(
                "update rooms set name = @name where id = @id returning id, name", new { id, name });
            return room is null ? new RenameResult.NotFound() : new RenameResult.Renamed(room);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new RenameResult.NameTaken();
        }
    }

    /// <returns>False when there is no such Room.</returns>
    public async Task<bool> DeleteAsync(Guid id)
    {
        IReadOnlyList<string> unassigned = [];
        // Its Devices leave the Room, so their Alerts end as when a Device is moved.
        var deleted = await alerts.DeleteRoomAsync(id, async () =>
        {
            await using var conn = await db.OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();
            unassigned = (await conn.QueryAsync<string>(
                "select id from devices where room_id = @id and discovered_at is not null for update", new { id }, tx)).ToList();
            if (await conn.ExecuteAsync("delete from rooms where id = @id", new { id }, tx) == 0)
                return (false, []);
            await tx.CommitAsync();
            return (true, unassigned);
        });
        if (!deleted)
            return false;
        foreach (var deviceId in unassigned)
            await devices.PublishChangedAsync(deviceId);
        return true;
    }

    public abstract record RenameResult
    {
        public sealed record Renamed(Room Room) : RenameResult;

        public sealed record NotFound : RenameResult;

        public sealed record NameTaken : RenameResult;
    }
}
