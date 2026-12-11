using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Auth;
using SettleDesk.Infrastructure.Persistence.Postgres;
using SettleDesk.Infrastructure.Persistence.Seed;

namespace SettleDesk.Infrastructure.Persistence;

/// <summary>Applies migrations and loads the demo data. Safe to run more than once.</summary>
public sealed class DatabaseInitializer(
    SettleDeskDbContext db,
    DatabaseOptions options,
    IPasswordHasher passwordHasher,
    ILoggerFactory loggerFactory,
    ILogger<DatabaseInitializer> logger)
{
    /// <summary>
    /// SQL Server: the EF Core migrations. PostgreSQL and Aurora DSQL: the hand-written set,
    /// one statement per transaction (ADR-0048).
    /// </summary>
    public async Task MigrateAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Applying database migrations for {Provider}", options.Provider);
        if (options.Provider == DatabaseProvider.Postgres)
        {
            var migrator = new PostgresSchemaMigrator(db, options, loggerFactory.CreateLogger<PostgresSchemaMigrator>());
            await migrator.MigrateAsync(cancellationToken);
            return;
        }

        await db.Database.MigrateAsync(cancellationToken);
    }

    public async Task SeedAsync(string userPassword, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userPassword);

        // Parents are saved before children so the order is valid with or without foreign keys.
        var counterparties = await AddMissingAsync(db.Counterparties, SeedData.Counterparties(), c => c.Id, cancellationToken);
        var contracts = await AddMissingAsync(db.Contracts, SeedData.Contracts(), c => c.Id, cancellationToken);
        var deliveries = await AddMissingAsync(db.Deliveries, SeedData.Deliveries(), d => d.Id, cancellationToken);
        var users = await AddMissingAsync(db.Users, SeedData.Users(passwordHasher.Hash(userPassword)), u => u.Id, cancellationToken);

        logger.LogInformation(
            "Seed complete: {Counterparties} counterparties, {Contracts} contracts, {Deliveries} deliveries, {Users} users added",
            counterparties, contracts, deliveries, users);
    }

    private async Task<int> AddMissingAsync<T>(
        DbSet<T> set,
        IReadOnlyList<T> items,
        Func<T, Guid> id,
        CancellationToken cancellationToken)
        where T : class
    {
        var existing = (await set.AsNoTracking().ToListAsync(cancellationToken)).Select(id).ToHashSet();
        var missing = items.Where(item => !existing.Contains(id(item))).ToList();
        set.AddRange(missing);
        await db.SaveChangesAsync(cancellationToken);
        return missing.Count;
    }
}
