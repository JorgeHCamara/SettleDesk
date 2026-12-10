using SettleDesk.Contracts.Settlement;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Application.Settlement;

/// <summary>
/// Relational writes of the settlement desk. Entities returned by the Find and List methods are
/// tracked: change them and call <see cref="SaveChangesAsync"/>, which commits everything pending
/// (invoice, discrepancies, settlement line, audit entries) in one transaction.
/// </summary>
public interface ISettlementRepository
{
    Task<IReadOnlyList<ContractCandidate>> ListContractCandidatesAsync(CancellationToken cancellationToken);

    Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Delivery>> ListDeliveriesAsync(Guid contractId, CancellationToken cancellationToken);

    Task<Delivery?> FindDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken);

    Task<Invoice?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);

    Task<Invoice?> FindInvoiceByDiscrepancyAsync(Guid discrepancyId, CancellationToken cancellationToken);

    /// <summary>Invoices compared with this delivery that are not released yet.</summary>
    Task<IReadOnlyList<Invoice>> ListUnreleasedInvoicesForDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts the invoice with its discrepancies and audit entries in one transaction.
    /// Returns false, and writes nothing, when an invoice with the same reference and issuer exists.
    /// </summary>
    Task<bool> TryAddInvoiceAsync(Invoice invoice, IReadOnlyCollection<AuditEntry> auditEntries, CancellationToken cancellationToken);

    void Add(AuditEntry entry);

    void Add(SettlementLine line);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ISettlementReadStore
{
    Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(CancellationToken cancellationToken);

    Task<InvoiceDto?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken);

    Task<SettlementQueueDto> GetQueueAsync(CancellationToken cancellationToken);

    /// <summary>The newest audit entries first, optionally for one entity.</summary>
    Task<IReadOnlyList<AuditEntryDto>> ListAuditAsync(Guid? entityId, int take, CancellationToken cancellationToken);
}
