using SettleDesk.Api.Auth;
using SettleDesk.Application.Trade;
using SettleDesk.Contracts.Trade;

namespace SettleDesk.Api.Endpoints;

internal static class TradeEndpoints
{
    public static IEndpointRouteBuilder MapTradeEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGet("/contracts", async (IContractReadStore store, CancellationToken ct) =>
                Results.Ok(await store.ListAsync(ct)))
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithTags("Contracts")
            .WithName("ListContracts")
            .Produces<IReadOnlyList<ContractDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        api.MapGet("/deliveries", async (IDeliveryReadStore store, CancellationToken ct) =>
                Results.Ok(await store.ListAsync(ct)))
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithTags("Deliveries")
            .WithName("ListDeliveries")
            .Produces<IReadOnlyList<DeliveryDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }
}
