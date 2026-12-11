using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Trade;
using SettleDesk.Contracts.Trade;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class DeliveryReadStore(SettleDeskDbContext db) : IDeliveryReadStore
{
    public async Task<IReadOnlyList<DeliveryDto>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await (
            from delivery in db.Deliveries.AsNoTracking()
            join contract in db.Contracts.AsNoTracking() on delivery.ContractId equals contract.Id
            orderby delivery.PlannedArrival, contract.Reference
            select new { Delivery = delivery, contract.Reference, contract.Unit, contract.Grade, contract.DockageAllowancePercent })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new DeliveryDto(
                r.Delivery.Id,
                r.Delivery.ContractId,
                r.Reference,
                r.Delivery.PlannedQuantity,
                r.Delivery.RealizedQuantity,
                r.Unit,
                r.Delivery.Status.ToString(),
                r.Delivery.OriginPort,
                r.Delivery.DestinationPort,
                r.Delivery.PlannedArrival,
                r.Delivery.RealizedOn,
                r.Grade,
                r.DockageAllowancePercent,
                r.Delivery.RealizedGrade,
                r.Delivery.RealizedDockagePercent))
            .ToList();
    }
}
