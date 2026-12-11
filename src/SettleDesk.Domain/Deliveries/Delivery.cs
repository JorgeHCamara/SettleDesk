using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Deliveries;

/// <summary>A shipment against a contract. Planned first, realized when the shipper confirms arrival.</summary>
public sealed class Delivery
{
    public const int PortMaxLength = 100;
    public const int GradeMaxLength = 50;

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

    /// <summary>The grade found at unload. Null when it was not graded.</summary>
    public string? RealizedGrade { get; private set; }

    /// <summary>Dockage found at unload, in percent of the delivered weight. Null when it was not measured.</summary>
    public decimal? RealizedDockagePercent { get; private set; }

    /// <summary>Records what actually arrived, with grade and dockage when they were assessed. A delivery can be realized once.</summary>
    public void Realize(decimal realizedQuantity, DateOnly realizedOn, string? realizedGrade = null, decimal? realizedDockagePercent = null)
    {
        if (Status == DeliveryStatus.Realized)
        {
            throw new DomainException("Delivery is already realized.");
        }

        if (realizedDockagePercent is < 0 or > 100)
        {
            throw new DomainException("Dockage must be between 0 and 100 percent.");
        }

        RealizedQuantity = Guard.NotNegative(realizedQuantity, nameof(RealizedQuantity));
        RealizedGrade = string.IsNullOrWhiteSpace(realizedGrade) ? null : Guard.NotBlank(realizedGrade, nameof(RealizedGrade), GradeMaxLength);
        RealizedDockagePercent = realizedDockagePercent;
        RealizedOn = realizedOn;
        Status = DeliveryStatus.Realized;
    }
}
