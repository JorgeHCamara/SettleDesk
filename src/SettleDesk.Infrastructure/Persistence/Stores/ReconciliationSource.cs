using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Stores;

/// <summary>
/// Reads the relational side with four plain queries and the document ledger with one scan.
/// Nothing is joined in the database, so the same code runs on SQL Server and on Aurora DSQL.
/// </summary>
internal sealed class ReconciliationSource(SettleDeskDbContext db, ILedgerScan ledger) : IReconciliationSource
{
    public async Task<ReconciliationSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        var openDiscrepancies = (await db.Discrepancies.AsNoTracking()
                .Where(discrepancy => discrepancy.Status == DiscrepancyStatus.Open)
                .Select(discrepancy => discrepancy.InvoiceId)
                .ToListAsync(cancellationToken))
            .GroupBy(invoiceId => invoiceId)
            .ToDictionary(group => group.Key, group => group.Count());

        var invoices = (await db.Invoices.AsNoTracking()
                .Select(invoice => new
                {
                    invoice.Id,
                    invoice.Reference,
                    invoice.Status,
                    invoice.Amount,
                    invoice.Quantity,
                    invoice.Currency,
                    invoice.DeliveryId,
                    invoice.CreatedAt,
                })
                .ToListAsync(cancellationToken))
            .Select(invoice => new InvoiceFact(
                invoice.Id, invoice.Reference, invoice.Status, invoice.Amount, invoice.Quantity, invoice.Currency,
                invoice.DeliveryId, invoice.CreatedAt, openDiscrepancies.GetValueOrDefault(invoice.Id)))
            .ToList();

        var lines = await db.SettlementLines.AsNoTracking()
            .Select(line => new SettlementLineFact(line.Id, line.InvoiceId, line.Amount, line.Quantity, line.Currency))
            .ToListAsync(cancellationToken);

        var contractReferences = await db.Contracts.AsNoTracking()
            .ToDictionaryAsync(contract => contract.Id, contract => contract.Reference, cancellationToken);
        var deliveries = (await db.Deliveries.AsNoTracking().ToListAsync(cancellationToken))
            .Select(delivery => new DeliveryFact(
                delivery.Id,
                contractReferences.GetValueOrDefault(delivery.ContractId) ?? $"contract {delivery.ContractId:D}",
                delivery.Status,
                delivery.PlannedArrival,
                delivery.PlannedQuantity,
                delivery.RealizedQuantity))
            .ToList();

        var documents = (await ledger.ListAsync(cancellationToken))
            .Select(item => new DocumentFact(item.DocumentId, item.Status, item.UpdatedAt))
            .ToList();

        return new ReconciliationSnapshot(invoices, lines, deliveries, documents);
    }
}
