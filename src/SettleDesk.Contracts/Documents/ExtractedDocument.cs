namespace SettleDesk.Contracts.Documents;

/// <summary>
/// The structured fields read from one trade document. This is the JSON stored in the
/// ledger and sent to the matching worker. Fields a document type does not carry are null.
/// </summary>
public sealed record ExtractedDocument
{
    /// <summary>BillOfLading, CommercialInvoice or PackingList.</summary>
    public required string DocumentType { get; init; }

    /// <summary>The document's own number, for example INV-8841.</summary>
    public required string DocumentReference { get; init; }

    public string? ContractReference { get; init; }

    public ExtractedParties Parties { get; init; } = new();

    public string? Commodity { get; init; }

    public decimal? Quantity { get; init; }

    /// <summary>Singular unit, for example "tonne".</summary>
    public string? QuantityUnit { get; init; }

    public decimal? GrossWeightKg { get; init; }

    public decimal? NetWeightKg { get; init; }

    /// <summary>ISO 4217 code, for example CAD.</summary>
    public string? Currency { get; init; }

    public decimal? UnitPrice { get; init; }

    public decimal? TotalAmount { get; init; }

    public DateOnly? DocumentDate { get; init; }

    public string? PortOfLoading { get; init; }

    public string? PortOfDischarge { get; init; }
}

public sealed record ExtractedParties
{
    public string? Seller { get; init; }

    public string? Buyer { get; init; }

    public string? Broker { get; init; }

    public string? Carrier { get; init; }
}
