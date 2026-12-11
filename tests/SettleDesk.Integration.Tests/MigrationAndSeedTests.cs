using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Users;
using SettleDesk.Infrastructure.Persistence.Seed;

namespace SettleDesk.Integration.Tests;

[Collection(SqlServerCollection.Name)]
public class MigrationAndSeedTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Migrations_apply_with_nothing_pending()
    {
        await using var db = sql.CreateContext();

        (await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken)).Should().NotBeEmpty();
        (await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task Seed_contains_contract_CTR_1042_worth_288000_CAD()
    {
        await using var db = sql.CreateContext();

        var contract = await db.Contracts.SingleAsync(c => c.Reference == SeedData.Ctr1042Reference, TestContext.Current.CancellationToken);

        contract.Quantity.Should().Be(400m);
        contract.Unit.Should().Be("tonne");
        contract.Currency.Should().Be("CAD");
        contract.TotalValue.Should().Be(288_000.00m);
        contract.BuyerId.Should().Be(SeedData.HarbourAndGrainId);
        contract.UnitPrice.Should().Be(720.00m);
        contract.Grade.Should().Be("No. 1 Canada");
        contract.DockageAllowancePercent.Should().Be(1.0m);
    }

    [Fact]
    public async Task Seed_contains_a_pending_Moose_Jaw_to_Vancouver_delivery_for_CTR_1042()
    {
        await using var db = sql.CreateContext();

        var delivery = await db.Deliveries.SingleAsync(d => d.ContractId == SeedData.Ctr1042Id, TestContext.Current.CancellationToken);

        delivery.Status.Should().Be(DeliveryStatus.Pending);
        delivery.PlannedQuantity.Should().Be(400m);
        delivery.OriginPort.Should().Be("Moose Jaw");
        delivery.DestinationPort.Should().Be("Vancouver");
        delivery.RealizedGrade.Should().BeNull();
        delivery.RealizedDockagePercent.Should().BeNull();
    }

    [Fact]
    public async Task Seed_contains_one_user_for_each_role_and_the_named_counterparties()
    {
        await using var db = sql.CreateContext();

        var roles = await db.Users.Select(u => u.Role).ToListAsync(TestContext.Current.CancellationToken);
        var counterparties = await db.Counterparties.Select(c => c.Name).ToListAsync(TestContext.Current.CancellationToken);

        roles.Should().BeEquivalentTo(Enum.GetValues<UserRole>());
        counterparties.Should().Contain(["Northshore Grain Brokerage", "Harbour and Grain Terminals Ltd."]);
    }

    [Fact]
    public async Task Seeding_again_adds_nothing()
    {
        await sql.InitializeDatabaseAsync();
        await using var db = sql.CreateContext();

        (await db.Contracts.CountAsync(TestContext.Current.CancellationToken)).Should().Be(SeedData.Contracts().Count);
        (await db.Users.CountAsync(TestContext.Current.CancellationToken)).Should().Be(5);
    }

    [Fact]
    public async Task Sql_server_rejects_a_contract_whose_counterparties_do_not_exist()
    {
        await using var db = sql.CreateContext();
        db.Contracts.Add(new Contract(Guid.NewGuid(), "CTR-9999", "Ghost cargo", 1m, "tonne", 1m, "CAD", "FOB",
            Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 1, 1)));

        var act = () => db.SaveChangesAsync();

        (await act.Should().ThrowAsync<DbUpdateException>()).WithInnerException<SqlException>();
    }

    [Fact]
    public async Task Contract_references_are_unique()
    {
        await using var db = sql.CreateContext();
        db.Contracts.Add(new Contract(Guid.NewGuid(), SeedData.Ctr1042Reference, "Duplicate", 1m, "tonne", 1m, "CAD", "FOB",
            SeedData.WascanaPlainsId, SeedData.HarbourAndGrainId, new DateOnly(2026, 1, 1)));

        var act = () => db.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
