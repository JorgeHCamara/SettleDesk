using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Operations;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class SettlementStatisticsStore(SettleDeskDbContext db) : ISettlementStatistics
{
    public async Task<SettlementStatistics> GetAsync(CancellationToken cancellationToken)
    {
        var invoices = await db.Invoices.AsNoTracking()
            .GroupBy(i => i.Status)
            .Select(g => new { Status = g.Key, Count = g.LongCount() })
            .ToListAsync(cancellationToken);
        var discrepancies = await db.Discrepancies.AsNoTracking()
            .Where(d => d.Status == DiscrepancyStatus.Open)
            .GroupBy(d => d.Type)
            .Select(g => new { Type = g.Key, Count = g.LongCount() })
            .ToListAsync(cancellationToken);

        // Every status and type is present, with zero when there is none, so a series never disappears.
        var byStatus = Enum.GetValues<InvoiceStatus>().ToDictionary(s => s.ToString(), _ => 0L);
        foreach (var row in invoices)
        {
            byStatus[row.Status.ToString()] = row.Count;
        }

        var byType = Enum.GetValues<DiscrepancyType>().ToDictionary(t => t.ToString(), _ => 0L);
        foreach (var row in discrepancies)
        {
            byType[row.Type.ToString()] = row.Count;
        }

        return new SettlementStatistics(byStatus, byType);
    }
}
