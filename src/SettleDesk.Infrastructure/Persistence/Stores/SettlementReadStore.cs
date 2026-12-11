using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Settlement;
using SettleDesk.Contracts.Settlement;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class SettlementReadStore(SettleDeskDbContext db) : ISettlementReadStore
{
    public Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(CancellationToken cancellationToken) =>
        QueryAsync(db.Invoices, cancellationToken);

    public async Task<InvoiceDto?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        (await QueryAsync(db.Invoices.Where(i => i.Id == invoiceId), cancellationToken)).SingleOrDefault();

    public async Task<SettlementQueueDto> GetQueueAsync(CancellationToken cancellationToken)
    {
        var open = await QueryAsync(
            db.Invoices.Where(i => i.Status == InvoiceStatus.Held || i.Status == InvoiceStatus.Matched), cancellationToken);
        return new SettlementQueueDto(
            [.. open.Where(i => i.Status == nameof(InvoiceStatus.Held))],
            [.. open.Where(i => i.Status == nameof(InvoiceStatus.Matched))]);
    }

    public async Task<IReadOnlyList<AuditEntryDto>> ListAuditAsync(Guid? entityId, int take, CancellationToken cancellationToken)
    {
        var query = db.AuditEntries.AsNoTracking();
        if (entityId is { } id)
        {
            query = query.Where(a => a.EntityId == id);
        }

        var rows = await query.OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(take).ToListAsync(cancellationToken);
        return rows.Select(a => new AuditEntryDto(a.Id, a.At, a.Actor, a.Action, a.EntityType, a.EntityId, a.Detail)).ToList();
    }

    private async Task<IReadOnlyList<InvoiceDto>> QueryAsync(IQueryable<Invoice> invoices, CancellationToken cancellationToken)
    {
        var rows = await invoices.AsNoTracking().Include(i => i.Discrepancies)
            .OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Reference)
            .ToListAsync(cancellationToken);
        var contractIds = rows.Where(i => i.ContractId is not null).Select(i => i.ContractId!.Value).Distinct().ToList();
        var references = await db.Contracts.AsNoTracking()
            .Where(c => contractIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Reference, cancellationToken);

        return rows
            .Select(i => new InvoiceDto(
                i.Id,
                i.Reference,
                i.IssuerName,
                i.ContractId,
                i.ContractId is { } contractId ? references.GetValueOrDefault(contractId) : null,
                i.DeliveryId,
                i.DocumentId,
                i.Amount,
                i.Currency,
                i.Quantity,
                i.QuantityUnit,
                i.Status.ToString(),
                i.CreatedAt,
                i.ReleasedBy,
                i.ReleasedAt,
                [.. i.Discrepancies.OrderBy(d => d.RaisedAt).ThenBy(d => d.Type).Select(d => new DiscrepancyDto(
                    d.Id, d.Type.ToString(), d.Expected, d.Actual, d.Detail, d.Status.ToString(), d.RaisedAt,
                    d.ResolutionNote, d.ResolvedBy, d.ResolvedAt, d.PriceAdjustmentPerUnit))]))
            .ToList();
    }
}
