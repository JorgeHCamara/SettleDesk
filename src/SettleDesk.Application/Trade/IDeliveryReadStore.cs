using SettleDesk.Contracts.Trade;

namespace SettleDesk.Application.Trade;

public interface IDeliveryReadStore
{
    Task<IReadOnlyList<DeliveryDto>> ListAsync(CancellationToken cancellationToken);
}
