using B2BShop.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace B2BShop.Api.Tests;

/// <summary>
/// One PostgreSQL container for the whole test run. All migrations are applied once to a
/// template database; every test then gets its own copy (CREATE DATABASE ... TEMPLATE),
/// which takes milliseconds instead of a container start plus all migrations.
/// Testcontainers removes the container when the test process ends.
/// </summary>
public static class TestDatabaseServer
{
    private const string TemplateDatabase = "b2bshop_template";

    private static readonly Lazy<Task<PostgreSqlContainer>> Server = new(StartAsync);

    // CREATE DATABASE from the same template must not run concurrently.
    private static readonly SemaphoreSlim CreateLock = new(1, 1);

    /// <summary>Creates a new database and returns its connection string.</summary>
    /// <param name="migrated">True: a copy of the fully migrated template. False: an empty database.</param>
    public static async Task<string> CreateDatabaseAsync(bool migrated)
    {
        var server = await Server.Value;
        var name = $"test_{Guid.NewGuid():N}";
        var template = migrated ? TemplateDatabase : "template0";

        await CreateLock.WaitAsync();
        try
        {
            await ExecuteOnServerAsync(server, $"""CREATE DATABASE "{name}" TEMPLATE "{template}" """);
        }
        finally
        {
            CreateLock.Release();
        }

        return ConnectionString(server, name);
    }

    public static async Task DropDatabaseAsync(string connectionString)
    {
        var name = new NpgsqlConnectionStringBuilder(connectionString).Database;
        await using (var connection = new NpgsqlConnection(connectionString))
        {
            // Only this test's pool; other tests keep their connections.
            NpgsqlConnection.ClearPool(connection);
        }
        await ExecuteOnServerAsync(await Server.Value, $"""DROP DATABASE IF EXISTS "{name}" WITH (FORCE)""");
    }

    private static async Task<PostgreSqlContainer> StartAsync()
    {
        var server = new PostgreSqlBuilder("postgres:17").Build();
        await server.StartAsync();

        await ExecuteOnServerAsync(server, $"""CREATE DATABASE "{TemplateDatabase}" """);
        var options = new DbContextOptionsBuilder<ShopDbContext>()
            .UseNpgsql(ConnectionString(server, TemplateDatabase))
            .Options;
        await using (var context = new ShopDbContext(options))
        {
            await context.Database.MigrateAsync();
        }

        // A template must have no open connections when it is copied.
        NpgsqlConnection.ClearAllPools();
        return server;
    }

    private static string ConnectionString(PostgreSqlContainer server, string database) =>
        new NpgsqlConnectionStringBuilder(server.GetConnectionString()) { Database = database }.ConnectionString;

    private static async Task ExecuteOnServerAsync(PostgreSqlContainer server, string sql)
    {
        // Pooling off: connections to the maintenance database must not stay open.
        var builder = new NpgsqlConnectionStringBuilder(server.GetConnectionString())
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
