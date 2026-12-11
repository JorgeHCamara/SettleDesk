using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Endpoints;

/// <summary>
/// The reconciliation reports, for the analyst and the operator. The run is started by the
/// schedule, or by the operator under /api/admin/reconciliation/run.
/// </summary>
internal static class ReconciliationEndpoints
{
    private const int PageSize = 50;

    public static IEndpointRouteBuilder MapReconciliationEndpoints(this IEndpointRouteBuilder api)
    {
        var reports = api.MapGroup("/reconciliation/reports")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Analyst), nameof(UserRole.Operator)))
            .WithTags("Reconciliation")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        reports.MapGet("/", async (IReconciliationReportStore store, CancellationToken ct) =>
                Results.Ok(await store.ListAsync(PageSize, ct)))
            .WithName("ListReconciliationReports")
            .WithSummary("The latest reconciliation reports, newest first, without their leftovers.")
            .Produces<IReadOnlyList<ReconciliationReportSummaryDto>>();

        reports.MapGet("/{id:guid}", async (Guid id, IReconciliationReportStore store, CancellationToken ct) =>
                await store.FindAsync(id, ct) is { } report
                    ? Results.Ok(report)
                    : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found", detail: "There is no such reconciliation report."))
            .WithName("GetReconciliationReport")
            .WithSummary("One report with everything it found that still needs a person.")
            .Produces<ReconciliationReportDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }
}
