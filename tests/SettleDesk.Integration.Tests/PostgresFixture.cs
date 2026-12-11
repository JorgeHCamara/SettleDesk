using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Persistence.Postgres;
using SettleDesk.Infrastructure.Security;
using Testcontainers.PostgreSql;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// One PostgreSQL container for the Postgres provider tests. PostgreSQL 16 is the version
/// Aurora DSQL is compatible with. The schema comes from the hand-written migration set and
/// has no foreign keys, as on Aurora DSQL.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:16.16-bookworm";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
        await InitializeAsync(ConnectionString);
    }

    public SettleDeskDbContext CreateContext() => CreateContext(ConnectionString);

    /// <summary>The same options the hosts build for Database:Provider = Postgres.</summary>
    public static SettleDeskDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<SettleDeskDbContext>()
            .UseNpgsql(connectionString)
            .AddInterceptors(new ReferenceGuardInterceptor())
            .Options);

    public static DatabaseInitializer CreateInitializer(SettleDeskDbContext db, string connectionString) =>
        new(
            db,
            new DatabaseOptions(DatabaseProvider.Postgres, connectionString, DsqlEndpoint: null),
            new Pbkdf2PasswordHasher(),
            NullLoggerFactory.Instance,
            NullLogger<DatabaseInitializer>.Instance);

    private static async Task InitializeAsync(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        var initializer = CreateInitializer(db, connectionString);
        await initializer.MigrateAsync(CancellationToken.None);
        await initializer.SeedAsync(SqlServerFixture.SeedPassword, CancellationToken.None);
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
