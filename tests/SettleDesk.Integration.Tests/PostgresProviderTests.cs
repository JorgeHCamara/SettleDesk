using Amazon.AuroraDsql.EntityFrameworkCore.Extensions;
using Amazon.AuroraDsql.Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Domain.Settlement;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Persistence.Postgres;
using SettleDesk.Infrastructure.Persistence.Seed;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The Postgres provider against a real PostgreSQL: the hand-written migration set, the seed,
/// every table through EF Core, and the reference checks that stand in for foreign keys.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresProviderTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_migration_set_applies_once_and_running_it_again_changes_nothing()
    {
        await using var db = postgres.CreateContext();
        var migrator = new PostgresSchemaMigrator(
            db,
            new DatabaseOptions(DatabaseProvider.Postgres, postgres.ConnectionString, DsqlEndpoint: null),
            NullLogger<PostgresSchemaMigrator>.Instance);

        var second = await migrator.MigrateAsync(Ct);

        second.Should().BeEmpty("the fixture already applied every script");
        var versions = await db.Database.SqlQueryRaw<string>("""SELECT "Version" AS "Value" FROM schema_migrations""").ToListAsync(Ct);
        versions.Should().BeEquivalentTo(PostgresSchemaMigrator.ReadScripts().Select(script => script.Version));
        versions.Should().Contain(["0001_initial_schema", "0002_reconciliation_reports", "0003_quality_terms"]);
    }

    [Fact]
    public async Task The_schema_has_no_foreign_keys()
    {
        await using var db = postgres.CreateContext();

        var foreignKeys = await db.Database
            .SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM information_schema.table_constraints WHERE constraint_type = 'FOREIGN KEY'""")
            .SingleAsync(Ct);

        foreignKeys.Should().Be(0, "Aurora DSQL does not enforce foreign keys, so the set declares none");
    }

    [Fact]
    public async Task Every_table_and_column_of_the_model_exists_in_the_hand_written_schema()
    {
        await using var db = postgres.CreateContext();

        var columns = await db.Database
            .SqlQueryRaw<string>("""SELECT table_name || '.' || column_name AS "Value" FROM information_schema.columns WHERE table_schema = 'public'""")
            .ToListAsync(Ct);
        var expected = db.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties().Select(property => $"{entity.GetTableName()}.{property.GetColumnName()}"))
            .ToList();

        columns.Where(column => !column.StartsWith("schema_migrations.", StringComparison.Ordinal))
            .Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Every_unique_index_of_the_model_exists_in_the_hand_written_schema()
    {
        await using var db = postgres.CreateContext();

        var unique = await db.Database
            .SqlQueryRaw<string>("""SELECT indexname AS "Value" FROM pg_indexes WHERE schemaname = 'public' AND indexdef LIKE 'CREATE UNIQUE INDEX%'""")
            .ToListAsync(Ct);
        var expected = db.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetIndexes().Where(index => index.IsUnique).Select(index => index.GetDatabaseName()!))
            .ToList();

        unique.Should().Contain(expected);
    }

    [Fact]
    public async Task The_seed_reads_back_through_EF_Core()
    {
        await using var db = postgres.CreateContext();

        var contract = await db.Contracts.SingleAsync(c => c.Reference == SeedData.Ctr1042Reference, Ct);
        var delivery = await db.Deliveries.SingleAsync(d => d.ContractId == SeedData.Ctr1042Id, Ct);

        contract.TotalValue.Should().Be(288_000.00m);
        contract.ContractDate.Should().Be(new DateOnly(2026, 9, 14));
        delivery.Status.Should().Be(DeliveryStatus.Pending);
        (await db.Users.CountAsync(Ct)).Should().Be(5);
        (await db.Invoices.CountAsync(Ct)).Should().Be(0);
        (await db.Discrepancies.CountAsync(Ct)).Should().Be(0);
        (await db.SettlementLines.CountAsync(Ct)).Should().Be(0);
        (await db.AuditEntries.CountAsync(Ct)).Should().Be(0);
        (await db.Submissions.CountAsync(Ct)).Should().Be(0);
        (await db.Documents.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task A_row_that_points_at_nothing_is_refused_by_the_application()
    {
        await using var db = postgres.CreateContext();
        db.Deliveries.Add(new Delivery(Guid.NewGuid(), Guid.NewGuid(), 10m, "Moose Jaw", "Vancouver", new DateOnly(2027, 1, 5)));

        var act = () => db.SaveChangesAsync(Ct);

        (await act.Should().ThrowAsync<DbUpdateException>())
            .WithMessage("*Delivery.ContractId*refers to a Contract that does not exist*");
        await using var check = postgres.CreateContext();
        (await check.Deliveries.CountAsync(Ct)).Should().Be(4, "nothing was written");
    }

    [Fact]
    public async Task Without_the_reference_guard_the_database_itself_accepts_the_orphan()
    {
        // Shows what the guard is for: this schema, like Aurora DSQL, checks nothing.
        var orphanId = Guid.NewGuid();
        await using (var unguarded = new SettleDeskDbContext(
            new DbContextOptionsBuilder<SettleDeskDbContext>().UseNpgsql(postgres.ConnectionString).Options))
        {
            unguarded.Deliveries.Add(new Delivery(orphanId, Guid.NewGuid(), 10m, "Moose Jaw", "Vancouver", new DateOnly(2027, 1, 5)));
            await unguarded.SaveChangesAsync(Ct);
        }

        await using var cleanup = postgres.CreateContext();
        (await cleanup.Database.ExecuteSqlAsync($"""DELETE FROM deliveries WHERE "Id" = {orphanId}""", Ct)).Should().Be(1);
    }

    [Fact]
    public async Task A_row_that_points_at_an_existing_row_is_saved()
    {
        await using var db = postgres.CreateContext();
        var deliveryId = Guid.NewGuid();
        db.Deliveries.Add(new Delivery(deliveryId, SeedData.Ctr1042Id, 10m, "Moose Jaw", "Vancouver", new DateOnly(2027, 1, 5)));

        await db.SaveChangesAsync(Ct);

        await using var cleanup = postgres.CreateContext();
        (await cleanup.Database.ExecuteSqlAsync($"""DELETE FROM deliveries WHERE "Id" = {deliveryId}""", Ct)).Should().Be(1);
    }

    [Fact]
    public async Task Deleting_a_row_that_others_may_point_at_is_refused()
    {
        await using var db = postgres.CreateContext();
        var contract = await db.Contracts.SingleAsync(c => c.Reference == SeedData.Ctr1042Reference, Ct);
        db.Contracts.Remove(contract);

        var act = () => db.SaveChangesAsync(Ct);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_second_report_for_the_same_run_is_a_unique_violation_the_store_understands()
    {
        var runId = $"run-{Guid.NewGuid():N}";
        await using var first = postgres.CreateContext();
        await using var second = postgres.CreateContext();
        var now = new DateTimeOffset(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);

        var added = await Store(first).TryAddAsync(new ReconciliationReport(Guid.NewGuid(), runId, now), Ct);
        var duplicate = await Store(second).TryAddAsync(new ReconciliationReport(Guid.NewGuid(), runId, now), Ct);

        added.Should().BeTrue();
        duplicate.Should().BeFalse("SQLSTATE 23505 is read as 'already there'");
    }

    [Fact]
    public async Task A_report_with_its_leftovers_survives_the_round_trip()
    {
        var runId = $"run-{Guid.NewGuid():N}";
        var now = new DateTimeOffset(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);
        var leftover = new Leftover(LeftoverKind.HeldInvoice, "Invoice", Guid.NewGuid(), "INV-8841", "CAD 288,000.00 is on hold.");
        var report = new ReconciliationReport(Guid.NewGuid(), runId, now);
        report.RecordFindings(
            new ReconciliationSnapshot(
                [new InvoiceFact(leftover.EntityId, "INV-8841", InvoiceStatus.Held, 288_000m, 400m, "CAD", null, now, 1)], [], [], []),
            [leftover],
            now.AddSeconds(1));
        report.Complete(now.AddSeconds(2));
        await using (var write = postgres.CreateContext())
        {
            (await Store(write).TryAddAsync(report, Ct)).Should().BeTrue();
        }

        await using var read = postgres.CreateContext();
        var found = await Store(read).FindAsync(report.Id, Ct);
        var listed = await Store(read).ListAsync(50, Ct);

        found!.Status.Should().Be("Completed");
        found.StartedAt.Should().Be(now);
        found.CompletedAt.Should().Be(now.AddSeconds(2));
        found.Leftovers.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Kind = "HeldInvoice", EntityType = "Invoice", leftover.EntityId, Reference = "INV-8841", leftover.Detail });
        listed.Should().Contain(summary => summary.Id == report.Id && summary.LeftoverCount == 1);
    }

    [Theory]
    [InlineData(false, """CREATE UNIQUE INDEX IF NOT EXISTS "IX_a_b" ON a ("b")""")]
    [InlineData(true, """CREATE UNIQUE INDEX ASYNC IF NOT EXISTS "IX_a_b" ON a ("b")""")]
    public void Indexes_are_built_in_the_background_on_Aurora_DSQL_only(bool dsql, string expected)
    {
        const string script = """
            -- a comment; with a semicolon
            CREATE TABLE IF NOT EXISTS a (
                "b" uuid NOT NULL PRIMARY KEY
            );

            CREATE UNIQUE INDEX {{ASYNC}} IF NOT EXISTS "IX_a_b" ON a ("b");
            """;

        var statements = PostgresSchemaMigrator.SplitStatements(script, dsql);

        statements.Should().HaveCount(2);
        statements[0].Should().StartWith("CREATE TABLE IF NOT EXISTS a (");
        statements[1].Should().Be(expected);
    }

    [Fact]
    public void Every_statement_of_the_migration_set_is_valid_for_Aurora_DSQL_by_its_own_rules()
    {
        foreach (var (version, script) in PostgresSchemaMigrator.ReadScripts())
        {
            foreach (var statement in PostgresSchemaMigrator.SplitStatements(script, dsql: true))
            {
                statement.Should().NotContainEquivalentOf("REFERENCES", $"{version} must not declare foreign keys");
                statement.Should().NotContainEquivalentOf("SERIAL", $"{version} must not use sequences");
                statement.Should().NotContainEquivalentOf("jsonb", $"{version} must not use JSON column types");
                statement.Should().NotContain("{{", $"{version} must not leave a placeholder");
                statement.Should().Contain("IF NOT EXISTS", $"every statement of {version} must be safe to run twice");
                if (statement.Contains(" INDEX ", StringComparison.Ordinal))
                {
                    statement.Should().Contain(" INDEX ASYNC ", $"{version} must build indexes in the background on DSQL");
                }
            }
        }
    }

    [Fact]
    public async Task The_Aurora_DSQL_wiring_builds_the_same_model_without_a_connection()
    {
        // No cluster exists here, so nothing connects. This proves that the official adapter
        // loads next to EF Core 10, that the host wiring resolves, and that the adapter does
        // not turn the application's own keys into database-generated ones.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Postgres",
                ["Database:Dsql:Endpoint"] = "abcdefghijklmnopqrstuvwxyz.dsql.ca-central-1.on.aws",
                ["Aws:Region"] = "ca-central-1",
                ["AWS_ACCESS_KEY_ID"] = "test",
            })
            .Build();
        var previousKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
        var previousSecret = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", previousKey ?? "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", previousSecret ?? "test");
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddInfrastructure(configuration);
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SettleDeskDbContext>();

            scope.ServiceProvider.GetRequiredService<DatabaseOptions>().IsDsql.Should().BeTrue();
            db.Database.ProviderName.Should().NotBeNullOrEmpty();
            db.Model.GetEntityTypes().Should().HaveCount(11);
            foreach (var entity in db.Model.GetEntityTypes())
            {
                var key = entity.FindPrimaryKey()!.Properties.Single();
                key.ValueGenerated.Should().Be(
                    Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never,
                    $"{entity.ClrType.Name}.Id is made by the application, on every provider");
            }

            var sql = db.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Held).ToQueryString();
            sql.Should().Contain("FROM invoices");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", previousKey);
            Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", previousSecret);
        }
    }

    private static IReconciliationReportStore Store(SettleDeskDbContext db)
    {
        // The store is internal; the host registration is the way to it.
        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddScoped<IReconciliationReportStore, SettleDesk.Infrastructure.Persistence.Stores.ReconciliationReportStore>();
        return services.BuildServiceProvider().GetRequiredService<IReconciliationReportStore>();
    }
}
