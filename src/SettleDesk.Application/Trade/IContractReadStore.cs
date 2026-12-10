using SettleDesk.Contracts.Trade;

namespace SettleDesk.Application.Trade;

public interface IContractReadStore
{
    Task<IReadOnlyList<ContractDto>> ListAsync(CancellationToken cancellationToken);
}
