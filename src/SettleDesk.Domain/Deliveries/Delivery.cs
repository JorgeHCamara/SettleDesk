using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Deliveries;

/// <summary>A shipment against a contract. Planned first, realized when the shipper confirms arrival.</summary>
public sealed class Delivery
{
    public const int PortMaxLength = 100;

    private Delivery()
    {
        OriginPort = null!;
        DestinationPort = null!;
    }

    public Delivery(
        Guid id,
        Guid contractId,
        decimal plannedQuantity,
        string originPort,
        string destinationPort,
        DateOnly plannedArrival)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        ContractId = Guard.NotEmpty(contractId, nameof(ContractId));
        PlannedQuantity = Guard.Positive(plannedQuantity, nameof(PlannedQuantity));
        OriginPort = Guard.NotBlank(originPort, nameof(OriginPort), PortMaxLength);
        DestinationPort = Guard.NotBlank(destinationPort, nameof(DestinationPort), PortMaxLength);
        PlannedArrival = plannedArrival;
        Status = DeliveryStatus.Pending;
    }

    public Guid Id { get; private set; }

    public Guid ContractId { get; private set; }

    public decimal PlannedQuantity { get; private set; }

    public decimal? RealizedQuantity { get; private set; }

    public DeliveryStatus Status { get; private set; }

    public string OriginPort { get; private set; }

    public string DestinationPort { get; private set; }

    public DateOnly PlannedArrival { get; private set; }

    public DateOnly? RealizedOn { get; private set; }

    /// <summary>Records what actually arrived. A delivery can be realized once.</summary>
    public void Realize(decimal realizedQuantity, DateOnly realizedOn)
    {
        if (Status == DeliveryStatus.Realized)
        {
            throw new DomainException("Delivery is already realized.");
        }

        RealizedQuantity = Guard.NotNegative(realizedQuantity, nameof(RealizedQuantity));
        RealizedOn = realizedOn;
        Status = DeliveryStatus.Realized;
    }
}
