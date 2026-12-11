using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using SettleDesk.Api.Auth;
using SettleDesk.Application.Settlement;
using SettleDesk.Application.Trade;
using SettleDesk.Contracts.Settlement;
using SettleDesk.Contracts.Trade;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Endpoints;

internal static class SettlementEndpoints
{
    private const int AuditPageSize = 200;

    public static IEndpointRouteBuilder MapSettlementEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPut("/deliveries/{id:guid}/realize", RealizeAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Shipper)))
            .WithTags("Deliveries")
            .WithName("RealizeDelivery")
            .WithSummary("The shipper confirms the quantity that arrived. Invoices of the delivery are compared again.")
            .Produces<DeliveryDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/invoices", async (ISettlementReadStore store, CancellationToken ct) =>
                Results.Ok(await store.ListInvoicesAsync(ct)))
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithTags("Settlement")
            .WithName("ListInvoices")
            .Produces<IReadOnlyList<InvoiceDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        api.MapGet("/settlement/queue", async (ISettlementReadStore store, CancellationToken ct) =>
                Results.Ok(await store.GetQueueAsync(ct)))
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Analyst)))
            .WithTags("Settlement")
            .WithName("GetSettlementQueue")
            .WithSummary("Held invoices with their discrepancies, and matched invoices waiting for release.")
            .Produces<SettlementQueueDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/discrepancies/{id:guid}/resolve", ResolveAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Analyst)))
            .WithTags("Settlement")
            .WithName("ResolveDiscrepancy")
            .WithSummary("Closes a discrepancy. A note is required.")
            .Produces<InvoiceDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapPost("/invoices/{id:guid}/release", ReleaseAsync)
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Analyst)))
            .WithTags("Settlement")
            .WithName("ReleaseInvoice")
            .WithSummary("Releases an invoice with no open discrepancy for settlement.")
            .Produces<InvoiceDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        api.MapGet("/audit", async (Guid? entityId, ISettlementReadStore store, CancellationToken ct) =>
                Results.Ok(await store.ListAuditAsync(entityId, AuditPageSize, ct)))
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Analyst), nameof(UserRole.Operator)))
            .WithTags("Settlement")
            .WithName("ListAuditEntries")
            .WithSummary("The newest audit entries, optionally for one invoice, delivery or discrepancy.")
            .Produces<IReadOnlyList<AuditEntryDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> RealizeAsync(
        Guid id,
        RealizeDeliveryRequest request,
        ClaimsPrincipal user,
        RealizeDeliveryHandler handler,
        IDeliveryReadStore deliveries,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.RealizedQuantity < 0)
        {
            errors[nameof(request.RealizedQuantity)] = ["The realized quantity cannot be negative."];
        }

        if (request.RealizedOn is { } date && date > DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(1))
        {
            errors[nameof(request.RealizedOn)] = ["The realization date cannot be in the future."];
        }

        if (request.RealizedDockagePercent is < 0 or > 100)
        {
            errors[nameof(request.RealizedDockagePercent)] = ["Dockage is a percentage between 0 and 100."];
        }

        if (request.RealizedGrade is { Length: > Delivery.GradeMaxLength })
        {
            errors[nameof(request.RealizedGrade)] = [$"The grade can have at most {Delivery.GradeMaxLength} characters."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var result = await handler.HandleAsync(
            id, request.RealizedQuantity, request.RealizedOn,
            new DeliveryQuality(request.RealizedGrade, request.RealizedDockagePercent), Actor(user), ct);
        return result.Outcome switch
        {
            DeskOutcome.NotFound => NotFound("Delivery"),
            DeskOutcome.Rejected => Conflict(result.Error!),
            _ => Results.Ok((await deliveries.ListAsync(ct)).Single(d => d.Id == id)),
        };
    }

    private static async Task<IResult> ResolveAsync(
        Guid id,
        ResolveDiscrepancyRequest request,
        ClaimsPrincipal user,
        ResolveDiscrepancyHandler handler,
        ISettlementReadStore store,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Note))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.Note)] = ["A note saying how the discrepancy was resolved is required."],
            });
        }

        if (request.Note.Trim().Length > Domain.Settlement.Discrepancy.NoteMaxLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(request.Note)] = [$"The note can have at most {Domain.Settlement.Discrepancy.NoteMaxLength} characters."],
            });
        }

        var result = await handler.HandleAsync(id, request.Note, Actor(user), ct);
        return result.Outcome switch
        {
            DeskOutcome.NotFound => NotFound("Discrepancy"),
            DeskOutcome.Rejected => Conflict(result.Error!),
            _ => Results.Ok(await store.FindInvoiceAsync(result.InvoiceId!.Value, ct)),
        };
    }

    private static async Task<IResult> ReleaseAsync(
        Guid id, ClaimsPrincipal user, ReleaseInvoiceHandler handler, ISettlementReadStore store, CancellationToken ct)
    {
        var result = await handler.HandleAsync(id, Actor(user), ct);
        return result.Outcome switch
        {
            DeskOutcome.NotFound => NotFound("Invoice"),
            DeskOutcome.Rejected => Conflict(result.Error!),
            _ => Results.Ok(await store.FindInvoiceAsync(id, ct)),
        };
    }

    /// <summary>The audit trail records who acted by e-mail, which is the login name.</summary>
    private static string Actor(ClaimsPrincipal user) =>
        user.FindFirstValue(JwtRegisteredClaimNames.Email) ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? "unknown";

    private static IResult NotFound(string what) =>
        Results.Problem(title: $"{what} not found", statusCode: StatusCodes.Status404NotFound);

    private static IResult Conflict(string detail) =>
        Results.Problem(title: "Not possible in the current state", detail: detail, statusCode: StatusCodes.Status409Conflict);
}
