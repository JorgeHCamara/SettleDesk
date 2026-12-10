using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SettleDesk.Domain.Counterparties;

namespace SettleDesk.Infrastructure.Persistence.Configurations;

internal sealed class CounterpartyConfiguration : IEntityTypeConfiguration<Counterparty>
{
    public void Configure(EntityTypeBuilder<Counterparty> builder)
    {
        builder.ToTable("counterparties");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(Counterparty.NameMaxLength).IsRequired();
        builder.Property(c => c.Country).HasMaxLength(Counterparty.CountryLength).IsRequired();
        builder.HasIndex(c => c.Name).IsUnique();
    }
}
