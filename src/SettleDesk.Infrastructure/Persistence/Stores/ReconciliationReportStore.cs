using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Reconciliation;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class ReconciliationReportStore(SettleDeskDbContext db) : IReconciliationReportStore
{
    public Task<ReconciliationReport?> FindByRunIdAsync(string runId, CancellationToken cancellationToken) =>
        db.ReconciliationReports.FirstOrDefaultAsync(report => report.RunId == runId, cancellationToken);

    public async Task<bool> TryAddAsync(ReconciliationReport report, CancellationToken cancellationToken)
    {
        db.ReconciliationReports.Add(report);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<ReconciliationReportSummaryDto>> ListAsync(int take, CancellationToken cancellationToken)
    {
        // The leftovers column can be large and the list does not show it, so it is not read.
        var rows = await db.ReconciliationReports.AsNoTracking()
            .OrderByDescending(report => report.StartedAt)
            .Take(take)
            .Select(report => new
            {
                report.Id,
                report.RunId,
                report.Status,
                report.StartedAt,
                report.CompletedAt,
                report.InvoicesChecked,
                report.DeliveriesChecked,
                report.SettlementLinesChecked,
                report.DocumentsChecked,
                report.LeftoverCount,
                report.FailureReason,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new ReconciliationReportSummaryDto
            {
                Id = row.Id,
                RunId = row.RunId,
                Status = row.Status.ToString(),
                StartedAt = row.StartedAt,
                CompletedAt = row.CompletedAt,
                InvoicesChecked = row.InvoicesChecked,
                DeliveriesChecked = row.DeliveriesChecked,
                SettlementLinesChecked = row.SettlementLinesChecked,
                DocumentsChecked = row.DocumentsChecked,
                LeftoverCount = row.LeftoverCount,
                FailureReason = row.FailureReason,
            })
            .ToList();
    }

    public async Task<ReconciliationReportDto?> FindAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var report = await db.ReconciliationReports.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == reportId, cancellationToken);
        return report is null
            ? null
            : new ReconciliationReportDto
            {
                Id = report.Id,
                RunId = report.RunId,
                Status = report.Status.ToString(),
                StartedAt = report.StartedAt,
                CompletedAt = report.CompletedAt,
                InvoicesChecked = report.InvoicesChecked,
                DeliveriesChecked = report.DeliveriesChecked,
                SettlementLinesChecked = report.SettlementLinesChecked,
                DocumentsChecked = report.DocumentsChecked,
                LeftoverCount = report.LeftoverCount,
                FailureReason = report.FailureReason,
                Leftovers = report.Leftovers
                    .Select(leftover => new LeftoverDto(
                        leftover.Kind.ToString(), leftover.EntityType, leftover.EntityId, leftover.Reference, leftover.Detail))
                    .ToList(),
            };
    }
}
