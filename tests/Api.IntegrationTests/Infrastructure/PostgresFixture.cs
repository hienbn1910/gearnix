using Gearnix.Api.Data;
using Gearnix.Api.Modules.Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Gearnix.Api.IntegrationTests.Infrastructure.PostgresFixture))]

namespace Gearnix.Api.IntegrationTests.Infrastructure;

/// <summary>
/// One real PostgreSQL container shared by the whole integration test run.
/// Migrations and the seed are applied once here, the way deployment applies them, never at application startup.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    // PostgreSQL allows 100 connections by default. Every fresh database (CreateFreshDatabaseAsync) gets a connection
    // pool of its own, idle connections stay open for a while, and the concurrency tests open about 20 at once, so a
    // parallel run went past 100 ("53300: too many clients already"). The limit is raised for tests only.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17")
        .WithCommand("-c", "max_connections=300")
        .Build();

    public string ConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options;
        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.MigrateAsync();

        // The same seeder the seed command runs; in the Test environment it creates the roles only.
        // Note: tests share this database, and SeedTests also adds staff@demo.local and admin@demo.local,
        // so never assert on total user or role-member counts.
        await using var factory = new GearnixApiFactory(ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(CancellationToken.None);
    }

    /// <summary>
    /// A new, empty, migrated database in the same container, for the few tests that must see exactly what one run
    /// created (e.g. "the seed did not create this account"), which the shared database cannot show.
    /// </summary>
    public async Task<string> CreateFreshDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = $"fresh_{Guid.CreateVersion7():N}";
        await using (var connection = new NpgsqlConnection(ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            // The name is generated above, never user input, so building the statement as text is safe.
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await create.ExecuteNonQueryAsync(cancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = name }.ConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options;
        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.MigrateAsync(cancellationToken);
        return connectionString;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
