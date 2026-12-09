using HarbourWindow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(HarbourWindow.IntegrationTests.PostgresFixture))]

namespace HarbourWindow.IntegrationTests;

/// <summary>
/// One Postgres container per test run, on the same version as Neon (18.7). Each test gets its own
/// empty database from <see cref="CreateDatabaseAsync"/>, so tests never see each other's rows.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:18.7";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>Creates an empty database and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "hw_" + Guid.NewGuid().ToString("N");

        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand($"create database {name}", connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    /// <summary>A context configured exactly as the app configures it.</summary>
    public static HarbourWindowDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<HarbourWindowDbContext>();
        HarbourWindowDatabase.Configure(options, connectionString);
        return new HarbourWindowDbContext(options.Options);
    }

    /// <summary>Creates an empty database and applies every migration to it.</summary>
    public async Task<string> CreateMigratedDatabaseAsync(CancellationToken cancellationToken)
    {
        var connectionString = await CreateDatabaseAsync(cancellationToken);
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync(cancellationToken);
        return connectionString;
    }
}
