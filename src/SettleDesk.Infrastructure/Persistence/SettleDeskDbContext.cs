using Microsoft.EntityFrameworkCore;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Counterparties;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Domain.Settlement;
using SettleDesk.Domain.Users;

namespace SettleDesk.Infrastructure.Persistence;

public sealed class SettleDeskDbContext(DbContextOptions<SettleDeskDbContext> options) : DbContext(options)
{
    public DbSet<Counterparty> Counterparties => Set<Counterparty>();

    public DbSet<Contract> Contracts => Set<Contract>();

    public DbSet<Delivery> Deliveries => Set<Delivery>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Submission> Submissions => Set<Submission>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<Discrepancy> Discrepancies => Set<Discrepancy>();

    public DbSet<SettlementLine> SettlementLines => Set<SettlementLine>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<ReconciliationReport> ReconciliationReports => Set<ReconciliationReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(InfrastructureAssembly.Reference);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums are stored as text so the data reads the same on SQL Server and PostgreSQL.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }
}
