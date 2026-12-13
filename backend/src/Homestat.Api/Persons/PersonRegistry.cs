using System.Text.RegularExpressions;
using Dapper;
using Homestat.Api.Live;
using Npgsql;

namespace Homestat.Api.Persons;

public sealed partial class PersonRegistry(NpgsqlDataSource db, LiveEvents events)
{
    public Task<IReadOnlyList<Person>> ListAsync() => QueryAsync(null);

    public async Task<Person?> GetAsync(Guid id) => (await QueryAsync(id)).SingleOrDefault();

    /// <param name="creating">Whether the request makes a new Person, which needs an API key.</param>
    /// <returns>The request's problems, by field; empty when it is valid.</returns>
    public async Task<Dictionary<string, string[]>> ValidateAsync(PersonRequest person, bool creating)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(person.Name))
            errors["name"] = ["A Person needs a name."];
        if (Phone(person.Phone) is null)
            errors["phone"] = ["Give the WhatsApp number in international format, starting with + and the country code, e.g. +34 612 345 678."];
        if (creating && string.IsNullOrWhiteSpace(person.ApiKey))
            errors["apiKey"] = ["Give the API key CallMeBot sent the Person when they opted in."];
        if (person.RoomIds is { Count: > 0 } roomIds)
        {
            await using var conn = await db.OpenConnectionAsync();
            var ids = roomIds.Distinct().ToArray();
            if (await conn.ExecuteScalarAsync<int>("select count(*)::int from rooms where id = any(@ids)", new { ids }) != ids.Length)
                errors["roomIds"] = ["There is no such Room."];
        }
        return errors;
    }

    /// <remarks>The request must have passed <see cref="ValidateAsync"/>.</remarks>
    public async Task<Person> CreateAsync(PersonRequest person)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<Guid>(
            "insert into persons (name, phone, api_key, is_admin) values (@Name, @Phone, @ApiKey, @IsAdmin) returning id",
            new { Name = person.Name!.Trim(), Phone = Phone(person.Phone)!, ApiKey = person.ApiKey!.Trim(), person.IsAdmin }, tx);
        await SubscribeAsync(conn, tx, id, person.RoomIds);
        await tx.CommitAsync();
        var created = (await QueryAsync(id)).Single();
        events.Publish(LiveEventTypes.PersonCreated, created);
        return created;
    }

    /// <remarks>The request must have passed <see cref="ValidateAsync"/>.</remarks>
    /// <returns>The Person as edited, or null when there is no such Person.</returns>
    public async Task<Person?> EditAsync(Guid id, PersonRequest person)
    {
        var before = await GetAsync(id);
        await using var conn = await db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var apiKey = string.IsNullOrWhiteSpace(person.ApiKey) ? null : person.ApiKey.Trim();
        if (await conn.ExecuteAsync("""
                update persons set name = @Name, phone = @Phone, api_key = coalesce(@apiKey, api_key), is_admin = @IsAdmin
                where id = @id
                """, new { id, Name = person.Name!.Trim(), Phone = Phone(person.Phone)!, apiKey, person.IsAdmin }, tx) == 0)
            return null;
        await conn.ExecuteAsync("delete from subscriptions where person_id = @id", new { id }, tx);
        await SubscribeAsync(conn, tx, id, person.RoomIds);
        await tx.CommitAsync();
        var edited = (await QueryAsync(id)).Single();
        if (before is null || !Same(before, edited))
            events.Publish(LiveEventTypes.PersonChanged, edited);
        return edited;
    }

    /// <returns>False when there is no such Person.</returns>
    public async Task<bool> DeleteAsync(Guid id)
    {
        await using var conn = await db.OpenConnectionAsync();
        if (await conn.ExecuteAsync("delete from persons where id = @id", new { id }) == 0)
            return false;
        events.Publish(LiveEventTypes.PersonDeleted, new DeletedPerson(id));
        return true;
    }

    public async Task<IReadOnlyList<Guid>> SubscribersAsync(Guid roomId)
    {
        await using var conn = await db.OpenConnectionAsync();
        return (await conn.QueryAsync<Guid>("select person_id from subscriptions where room_id = @roomId", new { roomId })).ToList();
    }

    /// <summary>Subscribes exactly these Persons to the Room, all or nothing.</summary>
    public async Task<SetSubscribersResult> SetSubscribersAsync(Guid roomId, IReadOnlyList<Guid> personIds)
    {
        var ids = personIds.Distinct().ToArray();
        IReadOnlyList<Guid> changed;
        await using (var conn = await db.OpenConnectionAsync())
        {
            await using var tx = await conn.BeginTransactionAsync();
            // Locking the Room keeps it from being deleted, and its subscribers from being set by another call, until this one commits.
            if (await conn.ExecuteScalarAsync<int?>("select 1 from rooms where id = @roomId for update", new { roomId }, tx) is null)
                return new SetSubscribersResult.RoomNotFound();
            if ((await conn.QueryAsync<Guid>("select id from persons where id = any(@ids) for key share", new { ids }, tx)).Count() != ids.Length)
                return new SetSubscribersResult.UnknownPerson();
            var removed = await conn.QueryAsync<Guid>(
                "delete from subscriptions where room_id = @roomId and person_id <> all(@ids) returning person_id", new { roomId, ids }, tx);
            var added = await conn.QueryAsync<Guid>("""
                insert into subscriptions (person_id, room_id) select unnest(@ids), @roomId
                on conflict do nothing returning person_id
                """, new { roomId, ids }, tx);
            await tx.CommitAsync();
            changed = removed.Concat(added).ToList();
        }
        await PublishChangedAsync(changed);
        return new SetSubscribersResult.Set();
    }

    public abstract record SetSubscribersResult
    {
        public sealed record Set : SetSubscribersResult;

        public sealed record RoomNotFound : SetSubscribersResult;

        public sealed record UnknownPerson : SetSubscribersResult;
    }

    /// <summary>Tells the event stream about Persons whose Subscriptions changed outside the registry, such as a Room being deleted.</summary>
    public async Task PublishChangedAsync(IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            if ((await QueryAsync(id)).SingleOrDefault() is { } person)
                events.Publish(LiveEventTypes.PersonChanged, person);
        }
    }

    /// <returns>The number as CallMeBot takes it, or null when it isn't one.</returns>
    private static string? Phone(string? phone)
    {
        var compact = phone is null ? null : Separators().Replace(phone, "");
        return compact is not null && InternationalNumber().IsMatch(compact) ? compact : null;
    }

    private static async Task SubscribeAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid id, IReadOnlyList<Guid>? roomIds)
    {
        if (roomIds is { Count: > 0 })
            await conn.ExecuteAsync("insert into subscriptions (person_id, room_id) select @id, unnest(@rooms)", new { id, rooms = roomIds.Distinct().ToArray() }, tx);
    }

    /// <param name="id">Null for every Person.</param>
    private async Task<IReadOnlyList<Person>> QueryAsync(Guid? id)
    {
        await using var conn = await db.OpenConnectionAsync();
        var persons = await conn.QueryAsync<PersonRow>("""
            select id, name, phone, api_key as ApiKey, is_admin as IsAdmin from persons
            where @id::uuid is null or id = @id
            order by lower(name), id
            """, new { id });
        var rooms = (await conn.QueryAsync<(Guid PersonId, Guid RoomId)>("""
            select s.person_id, s.room_id from subscriptions s join rooms r on r.id = s.room_id
            where @id::uuid is null or s.person_id = @id
            order by lower(r.name), r.id
            """, new { id })).ToLookup(s => s.PersonId, s => s.RoomId);
        return persons.Select(p => new Person(p.Id, p.Name, p.Phone, Hint(p.ApiKey), p.IsAdmin, rooms[p.Id].ToList())).ToList();
    }

    // What REST shows: a new API key that ends the same way as the old one changes nothing anyone sees.
    private static bool Same(Person a, Person b) => a with { RoomIds = [] } == b with { RoomIds = [] } && a.RoomIds.SequenceEqual(b.RoomIds);

    private static string Hint(string apiKey) => apiKey.Length > 4 ? $"••••{apiKey[^2..]}" : "••••";

    [GeneratedRegex(@"[\s\-().]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^\+[1-9][0-9]{6,14}$")]
    private static partial Regex InternationalNumber();

    private sealed record DeletedPerson(Guid Id);

    private sealed record PersonRow(Guid Id, string Name, string Phone, string ApiKey, bool IsAdmin);
}
