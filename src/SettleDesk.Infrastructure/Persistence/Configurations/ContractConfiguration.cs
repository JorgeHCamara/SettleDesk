using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Counterparties;

namespace SettleDesk.Infrastructure.Persistence.Configurations;

internal sealed class ContractConfiguration : IEntityTypeConfiguration<Contract>
{
    public void Configure(EntityTypeBuilder<Contract> builder)
    {
        builder.ToTable("contracts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Reference).HasMaxLength(Contract.ReferenceMaxLength).IsRequired();
        builder.Property(c => c.Commodity).HasMaxLength(Contract.CommodityMaxLength).IsRequired();
        builder.Property(c => c.Quantity).HasPrecision(18, 4);
        builder.Property(c => c.Unit).HasMaxLength(Contract.UnitMaxLength).IsRequired();
        builder.Property(c => c.UnitPrice).HasPrecision(18, 4);
        builder.Property(c => c.Currency).HasMaxLength(Contract.CurrencyLength).IsRequired();
        builder.Property(c => c.Incoterm).HasMaxLength(Contract.IncotermMaxLength).IsRequired();
        builder.Property(c => c.Grade).HasMaxLength(Contract.GradeMaxLength);
        builder.Property(c => c.DockageAllowancePercent).HasPrecision(5, 2);
        builder.Ignore(c => c.TotalValue);
        builder.HasIndex(c => c.Reference).IsUnique();

        builder.HasOne<Counterparty>().WithMany().HasForeignKey(c => c.SellerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Counterparty>().WithMany().HasForeignKey(c => c.BuyerId).OnDelete(DeleteBehavior.Restrict);
    }
}
