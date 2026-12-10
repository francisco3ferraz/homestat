using Dapper;
using Npgsql;

namespace Homestat.Api.Storage;

// Must be registered before any other hosted service that uses the database:
// hosted services start one after another, in registration order.
public sealed class DatabaseMigrator(NpgsqlDataSource db, ILogger<DatabaseMigrator> log) : IHostedService
{
    private const string Prefix = "migrations/";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var conn = await db.OpenConnectionAsync(cancellationToken);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken);
        await conn.ExecuteAsync(
            "create table if not exists schema_migrations (name text primary key, applied_at timestamptz not null default now())",
            transaction: tx);
        var applied = (await conn.QueryAsync<string>("select name from schema_migrations", transaction: tx)).ToHashSet();

        var assembly = typeof(DatabaseMigrator).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix)).Order())
        {
            var name = resource[Prefix.Length..];
            if (applied.Contains(name))
                continue;
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            await conn.ExecuteAsync(await reader.ReadToEndAsync(cancellationToken), transaction: tx);
            await conn.ExecuteAsync("insert into schema_migrations (name) values (@name)", new { name }, tx);
            log.LogInformation("Applied migration {Migration}", name);
        }
        await tx.CommitAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
