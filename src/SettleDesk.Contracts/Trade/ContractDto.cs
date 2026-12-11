namespace SettleDesk.Contracts.Trade;

public sealed record ContractDto(
    Guid Id,
    string Reference,
    string Commodity,
    decimal Quantity,
    string Unit,
    decimal UnitPrice,
    string Currency,
    decimal TotalValue,
    string Incoterm,
    string Seller,
    string Buyer,
    DateOnly ContractDate,
    string? Grade = null,
    decimal? DockageAllowancePercent = null);
