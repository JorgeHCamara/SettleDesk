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

    public Task InitializeDatabaseAsync() => InitializeDatabaseAsync(ConnectionString);

    /// <summary>
    /// A second database on the same server, migrated and seeded. For tests that change the
    /// seeded rows (realizing a delivery) and must not disturb the other test classes.
    /// </summary>
    public async Task<string> CreateDatabaseAsync(string name)
    {
        var connectionString = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = name }.ConnectionString;
        await InitializeDatabaseAsync(connectionString);
        return connectionString;
    }

    public SettleDeskDbContext CreateContext() => CreateContext(ConnectionString);

    public static SettleDeskDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<SettleDeskDbContext>().UseSqlServer(connectionString).Options);

    private static async Task InitializeDatabaseAsync(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        var initializer = new DatabaseInitializer(
            db,
            new DatabaseOptions(DatabaseProvider.SqlServer, connectionString, DsqlEndpoint: null),
            new Pbkdf2PasswordHasher(),
            NullLoggerFactory.Instance,
            NullLogger<DatabaseInitializer>.Instance);
        await initializer.MigrateAsync(CancellationToken.None);
        await initializer.SeedAsync(SeedPassword, CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "sql-server";
}
