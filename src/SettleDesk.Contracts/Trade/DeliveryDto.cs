namespace SettleDesk.Contracts.Trade;

public sealed record DeliveryDto(
    Guid Id,
    Guid ContractId,
    string ContractReference,
    decimal PlannedQuantity,
    decimal? RealizedQuantity,
    string Unit,
    string Status,
    string OriginPort,
    string DestinationPort,
    DateOnly PlannedArrival,
    DateOnly? RealizedOn);
