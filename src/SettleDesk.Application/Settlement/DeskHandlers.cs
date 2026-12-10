using SettleDesk.Application.Processing;
using SettleDesk.Domain.Common;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Application.Settlement;

public enum DeskOutcome
{
    Done = 0,
    NotFound = 1,

    /// <summary>The request is understood but the current state does not allow it. <see cref="DeskResult.Error"/> says why.</summary>
    Rejected = 2,
}

public sealed record DeskResult(DeskOutcome Outcome, Guid? InvoiceId = null, string? Error = null)
{
    public static readonly DeskResult NotFound = new(DeskOutcome.NotFound);

    public static DeskResult Done(Guid? invoiceId = null) => new(DeskOutcome.Done, invoiceId);

    public static DeskResult Rejected(string error) => new(DeskOutcome.Rejected, Error: error);
}

/// <summary>
/// The shipper confirms what arrived. Invoices already compared with the delivery are compared
/// again with the realized quantity, so 392 of 400 bags turns a matched invoice into a held one.
/// </summary>
public sealed class RealizeDeliveryHandler(
    ISettlementRepository settlement, ILedger ledger, MatchingPolicy policy, TimeProvider timeProvider)
{
    public async Task<DeskResult> HandleAsync(
        Guid deliveryId, decimal realizedQuantity, DateOnly? realizedOn, string actor, CancellationToken cancellationToken)
    {
        var delivery = await settlement.FindDeliveryAsync(deliveryId, cancellationToken);
        if (delivery is null)
        {
            return DeskResult.NotFound;
        }

        var now = timeProvider.GetUtcNow();
        try
        {
            delivery.Realize(realizedQuantity, realizedOn ?? DateOnly.FromDateTime(now.UtcDateTime));
        }
        catch (DomainException exception)
        {
            return DeskResult.Rejected(exception.Message);
        }

        settlement.Add(AuditEntry.For(now, actor, AuditActions.DeliveryRealized, AuditActions.DeliveryEntity, delivery.Id,
            $"Realized {realizedQuantity:0.####} of {delivery.PlannedQuantity:0.####} planned."));

        var held = new List<Invoice>();
        var contract = await settlement.FindContractAsync(delivery.ContractId, cancellationToken);
        foreach (var invoice in await settlement.ListUnreleasedInvoicesForDeliveryAsync(delivery.Id, cancellationToken))
        {
            var wasHeld = invoice.Status == InvoiceStatus.Held;
            var facts = new InvoiceFacts(
                invoice.Reference, contract?.Reference, invoice.IssuerName, contract?.Commodity,
                invoice.Quantity, invoice.Amount, invoice.Currency, DocumentDate: null);
            var added = invoice.ApplyFindings(InvoiceMatcher.Evaluate(facts, contract, delivery, policy), now);
            if (added.Count == 0)
            {
                continue;
            }

            settlement.Add(AuditEntry.For(now, actor, AuditActions.InvoiceHeld, AuditActions.InvoiceEntity, invoice.Id,
                $"{invoice.Reference} held after delivery realization: {string.Join("; ", added.Select(d => d.Detail))}"));
            if (!wasHeld)
            {
                held.Add(invoice);
            }
        }

        await settlement.SaveChangesAsync(cancellationToken);

        // After the commit: the relational store decides, the ledger follows.
        foreach (var invoice in held)
        {
            await ledger.RecordAttemptAsync(
                new LedgerUpdate { DocumentId = invoice.DocumentId, SubmissionId = invoice.SubmissionId, NewStatus = LedgerStatus.NeedsAttention },
                cancellationToken);
        }

        return DeskResult.Done();
    }
}

/// <summary>The analyst closes one discrepancy with a note.</summary>
public sealed class ResolveDiscrepancyHandler(ISettlementRepository settlement, TimeProvider timeProvider)
{
    public async Task<DeskResult> HandleAsync(Guid discrepancyId, string? note, string actor, CancellationToken cancellationToken)
    {
        var invoice = await settlement.FindInvoiceByDiscrepancyAsync(discrepancyId, cancellationToken);
        if (invoice is null)
        {
            return DeskResult.NotFound;
        }

        var now = timeProvider.GetUtcNow();
        try
        {
            var discrepancy = invoice.ResolveDiscrepancy(discrepancyId, note ?? string.Empty, actor, now);
            settlement.Add(AuditEntry.For(now, actor, AuditActions.DiscrepancyResolved, AuditActions.DiscrepancyEntity, discrepancy.Id,
                $"{discrepancy.Type} on {invoice.Reference} resolved: {discrepancy.ResolutionNote}"));
        }
        catch (DomainException exception)
        {
            return DeskResult.Rejected(exception.Message);
        }

        await settlement.SaveChangesAsync(cancellationToken);
        return DeskResult.Done(invoice.Id);
    }
}

/// <summary>The analyst releases an invoice for settlement. Writes the settlement line and completes the ledger.</summary>
public sealed class ReleaseInvoiceHandler(ISettlementRepository settlement, ILedger ledger, TimeProvider timeProvider)
{
    public async Task<DeskResult> HandleAsync(Guid invoiceId, string actor, CancellationToken cancellationToken)
    {
        var invoice = await settlement.FindInvoiceAsync(invoiceId, cancellationToken);
        if (invoice is null)
        {
            return DeskResult.NotFound;
        }

        var now = timeProvider.GetUtcNow();
        try
        {
            invoice.Release(actor, now);
        }
        catch (DomainException exception)
        {
            return DeskResult.Rejected(exception.Message);
        }

        settlement.Add(new SettlementLine(Guid.CreateVersion7(), invoice, now));
        settlement.Add(AuditEntry.For(now, actor, AuditActions.InvoiceReleased, AuditActions.InvoiceEntity, invoice.Id,
            $"{invoice.Reference} released for {invoice.Currency} {invoice.Amount:0.00}."));
        await settlement.SaveChangesAsync(cancellationToken);

        await ledger.RecordAttemptAsync(
            new LedgerUpdate { DocumentId = invoice.DocumentId, SubmissionId = invoice.SubmissionId, NewStatus = LedgerStatus.Completed },
            cancellationToken);
        return DeskResult.Done(invoice.Id);
    }
}
