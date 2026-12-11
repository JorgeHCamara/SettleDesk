namespace SettleDesk.Contracts.Settlement;

public sealed record DiscrepancyDto(
    Guid Id,
    string Type,
    string Expected,
    string Actual,
    string Detail,
    string Status,
    DateTimeOffset RaisedAt,
    string? ResolutionNote,
    string? ResolvedBy,
    DateTimeOffset? ResolvedAt,
    decimal? PriceAdjustmentPerUnit = null);

public sealed record InvoiceDto(
    Guid Id,
    string Reference,
    string IssuerName,
    Guid? ContractId,
    string? ContractReference,
    Guid? DeliveryId,
    Guid DocumentId,
    decimal Amount,
    string Currency,
    decimal Quantity,
    string QuantityUnit,
    string Status,
    DateTimeOffset CreatedAt,
    string? ReleasedBy,
    DateTimeOffset? ReleasedAt,
    IReadOnlyList<DiscrepancyDto> Discrepancies);

/// <summary>The analyst's desk: invoices that are held, and matched invoices waiting for release.</summary>
public sealed record SettlementQueueDto(IReadOnlyList<InvoiceDto> Held, IReadOnlyList<InvoiceDto> Proposed);

public sealed record AuditEntryDto(Guid Id, DateTimeOffset At, string Actor, string Action, string EntityType, Guid EntityId, string Detail);

/// <summary>Grade and dockage are optional: send them when the unload assessed them.</summary>
public sealed record RealizeDeliveryRequest(
    decimal RealizedQuantity, DateOnly? RealizedOn, string? RealizedGrade = null, decimal? RealizedDockagePercent = null);

public sealed record ResolveDiscrepancyRequest(string? Note);
