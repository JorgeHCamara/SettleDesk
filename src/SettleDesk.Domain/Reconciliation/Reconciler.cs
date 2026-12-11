using System.Globalization;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Domain.Reconciliation;

/// <summary>What a reconciliation run can find that still needs a person.</summary>
public enum LeftoverKind
{
    /// <summary>An invoice is on hold with an open discrepancy.</summary>
    HeldInvoice,

    /// <summary>An invoice matched its contract and delivery but nobody released it.</summary>
    UnreleasedInvoice,

    /// <summary>An invoice is released and no settlement line was written for it.</summary>
    ReleasedWithoutSettlementLine,

    /// <summary>A settlement line does not carry the amount, quantity or currency of its invoice.</summary>
    SettlementLineMismatch,

    /// <summary>A settlement line points at an invoice that does not exist or is not released.</summary>
    OrphanSettlementLine,

    /// <summary>A delivery arrived and no invoice refers to it.</summary>
    DeliveredNotInvoiced,

    /// <summary>A delivery should have arrived and nobody confirmed it.</summary>
    DeliveryOverdue,

    /// <summary>A document did not reach the end of the pipeline.</summary>
    StuckDocument,
}

/// <summary>One thing a person has to look at.</summary>
public sealed record Leftover(LeftoverKind Kind, string EntityType, Guid EntityId, string Reference, string Detail);

public sealed record InvoiceFact(
    Guid Id,
    string Reference,
    InvoiceStatus Status,
    decimal Amount,
    decimal Quantity,
    string Currency,
    Guid? DeliveryId,
    DateTimeOffset CreatedAt,
    int OpenDiscrepancies);

public sealed record SettlementLineFact(Guid Id, Guid InvoiceId, decimal Amount, decimal Quantity, string Currency);

public sealed record DeliveryFact(
    Guid Id,
    string ContractReference,
    DeliveryStatus Status,
    DateOnly PlannedArrival,
    decimal PlannedQuantity,
    decimal? RealizedQuantity);

public sealed record DocumentFact(Guid DocumentId, LedgerStatus Status, DateTimeOffset UpdatedAt);

/// <summary>Everything one run compares, read once at its start.</summary>
public sealed record ReconciliationSnapshot(
    IReadOnlyList<InvoiceFact> Invoices,
    IReadOnlyList<SettlementLineFact> SettlementLines,
    IReadOnlyList<DeliveryFact> Deliveries,
    IReadOnlyList<DocumentFact> Documents);

/// <summary>How long something may wait before the report lists it.</summary>
public sealed record ReconciliationPolicy
{
    /// <summary>A matched invoice is listed when nobody released it for this long.</summary>
    public TimeSpan ReleaseAfter { get; init; } = TimeSpan.FromDays(2);

    /// <summary>A pending delivery is listed this many days after its planned arrival.</summary>
    public int DeliveryOverdueAfterDays { get; init; } = 3;

    /// <summary>A document still on its way through the pipeline is listed after this long.</summary>
    public TimeSpan StuckAfter { get; init; } = TimeSpan.FromHours(1);
}

/// <summary>
/// Compares settlements, deliveries and invoices, and the documents behind them. It changes
/// nothing: it lists what does not agree, so a person can decide.
/// </summary>
public static class Reconciler
{
    public static IReadOnlyList<Leftover> FindLeftovers(
        ReconciliationSnapshot snapshot,
        DateTimeOffset now,
        ReconciliationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(policy);

        var leftovers = new List<Leftover>();
        var invoices = snapshot.Invoices.ToDictionary(invoice => invoice.Id);
        var linesByInvoice = snapshot.SettlementLines.ToLookup(line => line.InvoiceId);

        foreach (var invoice in snapshot.Invoices.OrderBy(i => i.Reference, StringComparer.Ordinal))
        {
            AddInvoiceLeftovers(invoice, linesByInvoice[invoice.Id].ToList(), now, policy, leftovers);
        }

        foreach (var line in snapshot.SettlementLines)
        {
            if (!invoices.TryGetValue(line.InvoiceId, out var invoice))
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.OrphanSettlementLine, "SettlementLine", line.Id, Money(line.Amount, line.Currency),
                    $"The settlement line points at invoice {line.InvoiceId:D}, which does not exist."));
            }
            else if (invoice.Status != InvoiceStatus.Released)
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.OrphanSettlementLine, "SettlementLine", line.Id, invoice.Reference,
                    $"A settlement line exists for {invoice.Reference}, but the invoice is {invoice.Status}, not Released."));
            }
        }

        var invoicedDeliveries = snapshot.Invoices
            .Where(invoice => invoice.DeliveryId is not null)
            .Select(invoice => invoice.DeliveryId!.Value)
            .ToHashSet();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        foreach (var delivery in snapshot.Deliveries.OrderBy(d => d.PlannedArrival).ThenBy(d => d.Id))
        {
            if (delivery.Status == DeliveryStatus.Realized && !invoicedDeliveries.Contains(delivery.Id))
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.DeliveredNotInvoiced, "Delivery", delivery.Id, delivery.ContractReference,
                    $"{Number(delivery.RealizedQuantity ?? delivery.PlannedQuantity)} arrived for {delivery.ContractReference} and no invoice refers to this delivery."));
            }
            else if (delivery.Status == DeliveryStatus.Pending
                && delivery.PlannedArrival.AddDays(policy.DeliveryOverdueAfterDays) < today)
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.DeliveryOverdue, "Delivery", delivery.Id, delivery.ContractReference,
                    $"Planned to arrive on {delivery.PlannedArrival:yyyy-MM-dd} for {delivery.ContractReference}. Nobody confirmed the arrival."));
            }
        }

        foreach (var document in snapshot.Documents.OrderBy(d => d.UpdatedAt).ThenBy(d => d.DocumentId))
        {
            if (document.Status == LedgerStatus.NeedsAttention)
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.StuckDocument, "Document", document.DocumentId, document.DocumentId.ToString("D"),
                    "The pipeline gave up on this document. It waits in a dead-letter queue for a redrive or a quarantine."));
            }
            else if (document.Status is not (LedgerStatus.Completed or LedgerStatus.Quarantined)
                && now - document.UpdatedAt > policy.StuckAfter)
            {
                leftovers.Add(new Leftover(
                    LeftoverKind.StuckDocument, "Document", document.DocumentId, document.DocumentId.ToString("D"),
                    $"Status {document.Status} since {document.UpdatedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC. Nothing has moved it on."));
            }
        }

        return leftovers;
    }

    private static void AddInvoiceLeftovers(
        InvoiceFact invoice,
        List<SettlementLineFact> lines,
        DateTimeOffset now,
        ReconciliationPolicy policy,
        List<Leftover> leftovers)
    {
        switch (invoice.Status)
        {
            case InvoiceStatus.Held:
                leftovers.Add(new Leftover(
                    LeftoverKind.HeldInvoice, "Invoice", invoice.Id, invoice.Reference,
                    $"{Money(invoice.Amount, invoice.Currency)} is on hold with {invoice.OpenDiscrepancies} open discrepancy(ies)."));
                break;
            case InvoiceStatus.Draft or InvoiceStatus.Matched when now - invoice.CreatedAt > policy.ReleaseAfter:
                leftovers.Add(new Leftover(
                    LeftoverKind.UnreleasedInvoice, "Invoice", invoice.Id, invoice.Reference,
                    $"{Money(invoice.Amount, invoice.Currency)} is {invoice.Status} since {invoice.CreatedAt.UtcDateTime:yyyy-MM-dd} and was not released."));
                break;
            case InvoiceStatus.Released when lines.Count == 0:
                leftovers.Add(new Leftover(
                    LeftoverKind.ReleasedWithoutSettlementLine, "Invoice", invoice.Id, invoice.Reference,
                    $"{Money(invoice.Amount, invoice.Currency)} was released and no settlement line exists for it."));
                break;
            case InvoiceStatus.Released:
                foreach (var line in lines.Where(line =>
                    line.Amount != invoice.Amount
                    || line.Quantity != invoice.Quantity
                    || !string.Equals(line.Currency, invoice.Currency, StringComparison.Ordinal)))
                {
                    leftovers.Add(new Leftover(
                        LeftoverKind.SettlementLineMismatch, "SettlementLine", line.Id, invoice.Reference,
                        $"Settled {Money(line.Amount, line.Currency)} for {Number(line.Quantity)}; the invoice says {Money(invoice.Amount, invoice.Currency)} for {Number(invoice.Quantity)}."));
                }

                break;
        }
    }

    private static string Money(decimal amount, string currency) =>
        string.Create(CultureInfo.InvariantCulture, $"{currency} {amount:N2}");

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
