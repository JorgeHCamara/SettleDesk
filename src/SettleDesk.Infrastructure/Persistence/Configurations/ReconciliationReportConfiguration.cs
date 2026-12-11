using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SettleDesk.Domain.Reconciliation;

namespace SettleDesk.Infrastructure.Persistence.Configurations;

internal sealed class ReconciliationReportConfiguration : IEntityTypeConfiguration<ReconciliationReport>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public void Configure(EntityTypeBuilder<ReconciliationReport> builder)
    {
        builder.ToTable("reconciliation_reports");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.RunId).HasMaxLength(ReconciliationReport.RunIdMaxLength).IsRequired();
        builder.Property(r => r.FailureReason).HasMaxLength(ReconciliationReport.FailureReasonMaxLength);

        // The leftovers are read and written with their report and never queried on their
        // own, so they are one JSON text column. That also needs no foreign key, which
        // Aurora DSQL does not have.
        builder.Property(r => r.Leftovers)
            .HasConversion(
                leftovers => JsonSerializer.Serialize(leftovers, Json),
                text => JsonSerializer.Deserialize<List<Leftover>>(text, Json) ?? new List<Leftover>(),
                new ValueComparer<IReadOnlyList<Leftover>>(
                    (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
                    leftovers => leftovers.Aggregate(0, (hash, leftover) => HashCode.Combine(hash, leftover.GetHashCode())),
                    leftovers => leftovers.ToList()))
            .IsRequired();

        // One report per state machine execution, whatever a retried step does.
        builder.HasIndex(r => r.RunId).IsUnique();
        builder.HasIndex(r => r.StartedAt);
    }
}
