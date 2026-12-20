using Dapper;
using Homestat.Api.Rooms;
using Npgsql;

namespace Homestat.Api.Comparisons;

public sealed class ComparisonStore(NpgsqlDataSource db)
{
    /// <returns>Null when there is no such Metric.</returns>
    public async Task<ComparisonOptions?> OptionsAsync(string metric)
    {
        await using var conn = await db.OpenConnectionAsync();
        if (!await conn.ExecuteScalarAsync<bool>("select exists (select 1 from metrics where key = @metric)", new { metric }))
            return null;
        // An hour in which a Device moved can't be split, so it counts for the Room the Device was in when the hour began.
        var rooms = await conn.QueryAsync<Room>("""
            select r.id, r.name
            from rooms r
            where exists (
                select 1
                from placements p
                join readings_hourly h on h.device_id = p.device_id and h.hour >= p.started_at and (p.ended_at is null or h.hour < p.ended_at)
                where p.room_id = r.id and h.metric = @metric)
            order by lower(r.name), r.id
            """, new { metric });
        return new ComparisonOptions(rooms.ToList());
    }
}
