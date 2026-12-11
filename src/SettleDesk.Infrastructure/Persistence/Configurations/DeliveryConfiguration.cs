using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;

namespace SettleDesk.Infrastructure.Persistence.Configurations;

internal sealed class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("deliveries");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.PlannedQuantity).HasPrecision(18, 4);
        builder.Property(d => d.RealizedQuantity).HasPrecision(18, 4);
        builder.Property(d => d.RealizedGrade).HasMaxLength(Delivery.GradeMaxLength);
        builder.Property(d => d.RealizedDockagePercent).HasPrecision(5, 2);
        builder.Property(d => d.OriginPort).HasMaxLength(Delivery.PortMaxLength).IsRequired();
        builder.Property(d => d.DestinationPort).HasMaxLength(Delivery.PortMaxLength).IsRequired();
        builder.HasIndex(d => d.ContractId);

        builder.HasOne<Contract>().WithMany().HasForeignKey(d => d.ContractId).OnDelete(DeleteBehavior.Restrict);
    }
}
