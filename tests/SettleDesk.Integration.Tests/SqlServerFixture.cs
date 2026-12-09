using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Security;
using Testcontainers.MsSql;

namespace SettleDesk.Integration.Tests;

/// <summary>One SQL Server container for the test run, migrated and seeded through the real initializer.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string SeedPassword = "Test-Only-Passw0rd!";

    // Same image tag as docker-compose.yml.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04").Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "SettleDeskTests",
        }.ConnectionString;

        await InitializeDatabaseAsync();
    }

    public async Task InitializeDatabaseAsync()
    {
        await using var db = CreateContext();
        var initializer = new DatabaseInitializer(db, new Pbkdf2PasswordHasher(), NullLogger<DatabaseInitializer>.Instance);
        await initializer.MigrateAsync(CancellationToken.None);
        await initializer.SeedAsync(SeedPassword, CancellationToken.None);
    }

    public SettleDeskDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SettleDeskDbContext>().UseSqlServer(ConnectionString).Options);

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "sql-server";
}
