using Microsoft.EntityFrameworkCore;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Counterparties;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Documents;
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
