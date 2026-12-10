using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Settlement;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class SettlementRepository(SettleDeskDbContext db) : ISettlementRepository
{
    public async Task<IReadOnlyList<ContractCandidate>> ListContractCandidatesAsync(CancellationToken cancellationToken)
    {
        var rows = await (
            from contract in db.Contracts.AsNoTracking()
            join seller in db.Counterparties.AsNoTracking() on contract.SellerId equals seller.Id
            select new { Contract = contract, SellerName = seller.Name })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new ContractCandidate(r.Contract, r.SellerName)).ToList();
    }

    public Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken) =>
        db.Contracts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contractId, cancellationToken);

    public async Task<IReadOnlyList<Delivery>> ListDeliveriesAsync(Guid contractId, CancellationToken cancellationToken) =>
        await db.Deliveries.AsNoTracking().Where(d => d.ContractId == contractId).ToListAsync(cancellationToken);

    public Task<Delivery?> FindDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken) =>
        db.Deliveries.SingleOrDefaultAsync(d => d.Id == deliveryId, cancellationToken);

    public Task<Invoice?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        db.Invoices.Include(i => i.Discrepancies).SingleOrDefaultAsync(i => i.Id == invoiceId, cancellationToken);

    public Task<Invoice?> FindInvoiceByDiscrepancyAsync(Guid discrepancyId, CancellationToken cancellationToken) =>
        db.Invoices.Include(i => i.Discrepancies)
            .SingleOrDefaultAsync(i => i.Discrepancies.Any(d => d.Id == discrepancyId), cancellationToken);

    public async Task<IReadOnlyList<Invoice>> ListUnreleasedInvoicesForDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken) =>
        await db.Invoices.Include(i => i.Discrepancies)
            .Where(i => i.DeliveryId == deliveryId && i.Status != InvoiceStatus.Released)
            .ToListAsync(cancellationToken);

    public async Task<bool> TryAddInvoiceAsync(
        Invoice invoice, IReadOnlyCollection<AuditEntry> auditEntries, CancellationToken cancellationToken)
    {
        db.Invoices.Add(invoice);
        db.AuditEntries.AddRange(auditEntries);
        try
        {
            // One SaveChanges is one database transaction: invoice, discrepancies and audit
            // entries are committed together or not at all.
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);

    public void Add(SettlementLine line) => db.SettlementLines.Add(line);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    // SQL Server: 2601 is a duplicate key in a unique index, 2627 a unique constraint.
    // The Postgres provider (Phase 6) adds SQLSTATE 23505 here.
    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
