using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Trade;
using SettleDesk.Contracts.Trade;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class ContractReadStore(SettleDeskDbContext db) : IContractReadStore
{
    public async Task<IReadOnlyList<ContractDto>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await (
            from contract in db.Contracts.AsNoTracking()
            join seller in db.Counterparties.AsNoTracking() on contract.SellerId equals seller.Id
            join buyer in db.Counterparties.AsNoTracking() on contract.BuyerId equals buyer.Id
            orderby contract.Reference
            select new { Contract = contract, Seller = seller.Name, Buyer = buyer.Name })
            .ToListAsync(cancellationToken);

        // TotalValue is computed by the domain entity, so the rounding rule lives in one place.
        return rows
            .Select(r => new ContractDto(
                r.Contract.Id,
                r.Contract.Reference,
                r.Contract.Commodity,
                r.Contract.Quantity,
                r.Contract.Unit,
                r.Contract.UnitPrice,
                r.Contract.Currency,
                r.Contract.TotalValue,
                r.Contract.Incoterm,
                r.Seller,
                r.Buyer,
                r.Contract.ContractDate,
                r.Contract.Grade,
                r.Contract.DockageAllowancePercent))
            .ToList();
    }
}
