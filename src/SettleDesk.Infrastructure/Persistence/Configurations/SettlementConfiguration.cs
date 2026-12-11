using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Configurations;

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("invoices");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Reference).HasMaxLength(Invoice.ReferenceMaxLength).IsRequired();
        builder.Property(i => i.IssuerKey).HasMaxLength(Invoice.IssuerKeyMaxLength).IsRequired();
        builder.Property(i => i.IssuerName).HasMaxLength(Invoice.IssuerNameMaxLength).IsRequired();
        builder.Property(i => i.Amount).HasPrecision(18, 2);
        builder.Property(i => i.Currency).HasMaxLength(Invoice.CurrencyLength).IsRequired();
        builder.Property(i => i.Quantity).HasPrecision(18, 4);
        builder.Property(i => i.QuantityUnit).HasMaxLength(Invoice.UnitMaxLength).IsRequired();
        builder.Property(i => i.ReleasedBy).HasMaxLength(Discrepancy.ActorMaxLength);
        builder.Ignore(i => i.HasOpenDiscrepancies);

        // The last line of defence against a second invoice for the same document: one
        // invoice per reference and issuer, whatever the workers do.
        builder.HasIndex(i => new { i.Reference, i.IssuerKey }).IsUnique();
        builder.HasIndex(i => i.Status);
        builder.HasIndex(i => i.DeliveryId);
        builder.HasIndex(i => i.DocumentId);

        builder.HasOne<Contract>().WithMany().HasForeignKey(i => i.ContractId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Delivery>().WithMany().HasForeignKey(i => i.DeliveryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Document>().WithMany().HasForeignKey(i => i.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(i => i.Discrepancies).WithOne().HasForeignKey(d => d.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(i => i.Discrepancies).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class DiscrepancyConfiguration : IEntityTypeConfiguration<Discrepancy>
{
    public void Configure(EntityTypeBuilder<Discrepancy> builder)
    {
        builder.ToTable("discrepancies");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Expected).HasMaxLength(Discrepancy.ValueMaxLength).IsRequired();
        builder.Property(d => d.Actual).HasMaxLength(Discrepancy.ValueMaxLength).IsRequired();
        builder.Property(d => d.Detail).HasMaxLength(Discrepancy.DetailMaxLength).IsRequired();
        builder.Property(d => d.PriceAdjustmentPerUnit).HasPrecision(18, 4);
        builder.Property(d => d.ResolutionNote).HasMaxLength(Discrepancy.NoteMaxLength);
        builder.Property(d => d.ResolvedBy).HasMaxLength(Discrepancy.ActorMaxLength);
        builder.HasIndex(d => d.InvoiceId);
    }
}

internal sealed class SettlementLineConfiguration : IEntityTypeConfiguration<SettlementLine>
{
    public void Configure(EntityTypeBuilder<SettlementLine> builder)
    {
        builder.ToTable("settlement_lines");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.Quantity).HasPrecision(18, 4);
        builder.Property(l => l.Amount).HasPrecision(18, 2);
        builder.Property(l => l.Currency).HasMaxLength(Invoice.CurrencyLength).IsRequired();

        // One line per invoice: releasing twice cannot settle twice.
        builder.HasIndex(l => l.InvoiceId).IsUnique();
        builder.HasOne<Invoice>().WithMany().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Actor).HasMaxLength(AuditEntry.ActorMaxLength).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(AuditEntry.ActionMaxLength).IsRequired();
        builder.Property(a => a.EntityType).HasMaxLength(AuditEntry.EntityTypeMaxLength).IsRequired();
        builder.Property(a => a.Detail).HasMaxLength(AuditEntry.DetailMaxLength).IsRequired();
        builder.HasIndex(a => a.EntityId);
        builder.HasIndex(a => a.At);
    }
}
