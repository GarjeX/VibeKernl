using SaaS.Api.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace SaaS.IntegrationTests;

/// <summary>
/// Shared Testcontainers PostgreSQL 18 fixture for RLS and integration tests.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public PostgreSqlContainer Container { get; } = new PostgreSqlBuilder("postgres:18-alpine")
        .WithDatabase("saas_test")
        .WithUsername("saas_migrator")
        .WithPassword("migrator_dev_password")
        .Build();

    public string ConnectionString => Container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await Container.StartAsync();
        await DatabaseMigrator.MigrateAndSeedAsync(ConnectionString);
    }

    public async Task DisposeAsync()
    {
        await Container.DisposeAsync();
    }
}
