using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Settlement;

/// <summary>
/// A commercial invoice read from an uploaded document, for example INV-8841. It owns its
/// discrepancies. One invoice exists per reference and issuer; the database enforces that.
/// </summary>
public sealed class Invoice
{
    public const int ReferenceMaxLength = 64;
    public const int IssuerKeyMaxLength = 100;
    public const int IssuerNameMaxLength = 200;
    public const int UnitMaxLength = 16;
    public const int CurrencyLength = 3;
    public const string UnknownCurrency = "XXX";

    private readonly List<Discrepancy> _discrepancies = [];

    private Invoice()
    {
        Reference = null!;
        IssuerKey = null!;
        IssuerName = null!;
        Currency = null!;
        QuantityUnit = null!;
    }

    public Invoice(
        Guid id,
        string reference,
        string issuerName,
        Guid? issuerCounterpartyId,
        Guid? contractId,
        Guid? deliveryId,
        Guid documentId,
        Guid submissionId,
        decimal amount,
        string? currency,
        decimal quantity,
        string? quantityUnit,
        DateTimeOffset createdAt)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        Reference = Guard.NotBlank(reference, nameof(Reference), ReferenceMaxLength).ToUpperInvariant();
        IssuerName = string.IsNullOrWhiteSpace(issuerName) ? "Unknown issuer" : Guard.NotBlank(issuerName, nameof(IssuerName), IssuerNameMaxLength);
        IssuerCounterpartyId = issuerCounterpartyId;
        IssuerKey = BuildIssuerKey(issuerCounterpartyId, issuerName);
        ContractId = contractId;
        DeliveryId = deliveryId;
        DocumentId = Guard.NotEmpty(documentId, nameof(DocumentId));
        SubmissionId = Guard.NotEmpty(submissionId, nameof(SubmissionId));
        Amount = Guard.NotNegative(amount, nameof(Amount));
        Currency = string.IsNullOrWhiteSpace(currency) ? UnknownCurrency : currency.Trim().ToUpperInvariant();
        if (Currency.Length != CurrencyLength)
        {
            throw new DomainException("Currency must be a three-letter ISO 4217 code.");
        }

        Quantity = Guard.NotNegative(quantity, nameof(Quantity));
        QuantityUnit = string.IsNullOrWhiteSpace(quantityUnit) ? "unit" : Guard.NotBlank(quantityUnit, nameof(QuantityUnit), UnitMaxLength);
        Status = InvoiceStatus.Draft;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public string Reference { get; private set; }

    /// <summary>
    /// Identifies the issuer for the uniqueness rule: the counterparty id when the issuer is
    /// known, otherwise the normalized name from the document.
    /// </summary>
    public string IssuerKey { get; private set; }

    public string IssuerName { get; private set; }

    public Guid? IssuerCounterpartyId { get; private set; }

    public Guid? ContractId { get; private set; }

    public Guid? DeliveryId { get; private set; }

    /// <summary>The uploaded document the invoice was read from.</summary>
    public Guid DocumentId { get; private set; }

    public Guid SubmissionId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public decimal Quantity { get; private set; }

    public string QuantityUnit { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string? ReleasedBy { get; private set; }

    public DateTimeOffset? ReleasedAt { get; private set; }

    public IReadOnlyList<Discrepancy> Discrepancies => _discrepancies;

    public bool HasOpenDiscrepancies => _discrepancies.Exists(d => d.Status == DiscrepancyStatus.Open);

    public static string BuildIssuerKey(Guid? issuerCounterpartyId, string? issuerName)
    {
        if (issuerCounterpartyId is { } id)
        {
            return id.ToString("D");
        }

        var normalized = TextKey.Normalize(issuerName);
        var key = "name:" + (normalized.Length == 0 ? "UNKNOWN" : normalized);
        return key.Length <= IssuerKeyMaxLength ? key : key[..IssuerKeyMaxLength];
    }

    /// <summary>
    /// Applies the result of a comparison. No findings and nothing open means Matched. A
    /// finding whose type is already open is not raised twice. Returns the discrepancies added.
    /// </summary>
    public IReadOnlyList<Discrepancy> ApplyFindings(IReadOnlyList<MatchFinding> findings, DateTimeOffset at)
    {
        if (Status == InvoiceStatus.Released)
        {
            throw new DomainException("A released invoice cannot be matched again.");
        }

        var added = new List<Discrepancy>();
        foreach (var finding in findings)
        {
            if (_discrepancies.Exists(d => d.Type == finding.Type && d.Status == DiscrepancyStatus.Open))
            {
                continue;
            }

            var discrepancy = new Discrepancy(Guid.CreateVersion7(), Id, finding, at);
            _discrepancies.Add(discrepancy);
            added.Add(discrepancy);
        }

        Status = HasOpenDiscrepancies ? InvoiceStatus.Held : InvoiceStatus.Matched;
        return added;
    }

    /// <summary>Closes one discrepancy with the analyst's note. The invoice stays Held until it is released.</summary>
    public Discrepancy ResolveDiscrepancy(Guid discrepancyId, string note, string resolvedBy, DateTimeOffset resolvedAt)
    {
        var discrepancy = _discrepancies.Find(d => d.Id == discrepancyId)
            ?? throw new DomainException("Discrepancy does not belong to this invoice.");
        discrepancy.Resolve(note, resolvedBy, resolvedAt);
        return discrepancy;
    }

    /// <summary>Releases the invoice for settlement. Every discrepancy must be resolved first.</summary>
    public void Release(string releasedBy, DateTimeOffset releasedAt)
    {
        if (Status == InvoiceStatus.Released)
        {
            throw new DomainException("Invoice is already released.");
        }

        if (Status == InvoiceStatus.Draft)
        {
            throw new DomainException("Invoice has not been matched yet.");
        }

        if (HasOpenDiscrepancies)
        {
            throw new DomainException("Resolve every discrepancy before releasing the invoice.");
        }

        ReleasedBy = Guard.NotBlank(releasedBy, nameof(ReleasedBy), Discrepancy.ActorMaxLength);
        ReleasedAt = releasedAt;
        Status = InvoiceStatus.Released;
    }
}
