using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Settlement;

/// <summary>One difference between an invoice and what the contract and the delivery say.</summary>
public sealed class Discrepancy
{
    public const int ValueMaxLength = 100;
    public const int DetailMaxLength = 500;
    public const int NoteMaxLength = 1000;
    public const int ActorMaxLength = 200;

    private Discrepancy()
    {
        Expected = null!;
        Actual = null!;
        Detail = null!;
    }

    internal Discrepancy(Guid id, Guid invoiceId, MatchFinding finding, DateTimeOffset raisedAt)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        InvoiceId = Guard.NotEmpty(invoiceId, nameof(InvoiceId));
        Type = finding.Type;
        Expected = Guard.NotBlank(finding.Expected, nameof(Expected), ValueMaxLength);
        Actual = Guard.NotBlank(finding.Actual, nameof(Actual), ValueMaxLength);
        Detail = Guard.NotBlank(finding.Detail, nameof(Detail), DetailMaxLength);
        PriceAdjustmentPerUnit = finding.PriceAdjustmentPerUnit;
        Status = DiscrepancyStatus.Open;
        RaisedAt = raisedAt;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    public DiscrepancyType Type { get; private set; }

    /// <summary>What the contract or the delivery says, as text for the desk.</summary>
    public string Expected { get; private set; }

    /// <summary>What the invoice says.</summary>
    public string Actual { get; private set; }

    public string Detail { get; private set; }

    /// <summary>
    /// For a quality adjustment: the change to the contract price per unit, in the contract
    /// currency. Negative is a reduction. Null when no amount follows from the contract.
    /// </summary>
    public decimal? PriceAdjustmentPerUnit { get; private set; }

    public DiscrepancyStatus Status { get; private set; }

    public DateTimeOffset RaisedAt { get; private set; }

    public string? ResolutionNote { get; private set; }

    public string? ResolvedBy { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    internal void Resolve(string note, string resolvedBy, DateTimeOffset resolvedAt)
    {
        if (Status == DiscrepancyStatus.Resolved)
        {
            throw new DomainException("Discrepancy is already resolved.");
        }

        ResolutionNote = Guard.NotBlank(note, "Resolution note", NoteMaxLength);
        ResolvedBy = Guard.NotBlank(resolvedBy, nameof(ResolvedBy), ActorMaxLength);
        ResolvedAt = resolvedAt;
        Status = DiscrepancyStatus.Resolved;
    }
}
