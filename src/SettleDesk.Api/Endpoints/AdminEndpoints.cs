using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using SettleDesk.Application.Operations;
using SettleDesk.Contracts.Operations;
using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Endpoints;

/// <summary>
/// The operator's tools under /api/admin: queue depths, the dead-letter queues, redrive,
/// rerun and quarantine. Operator role only; Traefik also checks the token at the edge.
/// </summary>
internal static class AdminEndpoints
{
    public const int ReasonMaxLength = 300;

    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder api)
    {
        var admin = api.MapGroup("/admin")
            .RequireAuthorization(policy => policy.RequireRole(nameof(UserRole.Operator)))
            .WithTags("Operations")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        admin.MapGet("/queues", async (IQueueStatistics queues, CancellationToken ct) =>
                Results.Ok((await queues.GetAsync(ct)).Select(q => new QueueDepthDto(q.Queue, q.IsDeadLetter, q.Visible, q.InFlight))))
            .WithName("GetQueueDepths")
            .Produces<IReadOnlyList<QueueDepthDto>>();

        admin.MapGet("/dead-letters/{queue}", async (string queue, OperatorActions actions, CancellationToken ct) =>
                TryParseQueue(queue, out var parsed) ? Results.Ok(await actions.BrowseAsync(parsed, ct)) : UnknownQueue(queue))
            .WithName("BrowseDeadLetters")
            .WithSummary("The messages in ingest-dlq or match-dlq (queue is 'ingest' or 'match'). Looking does not move them.")
            .Produces<IReadOnlyList<DeadLetterDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/dead-letters/{queue}/redrive", RedriveAsync)
            .WithName("RedriveDeadLetters")
            .WithSummary("Moves every message back to its queue. Needs confirm 'REDRIVE' and a run id; a run id works once.")
            .Produces<RedriveResultDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapGet("/documents/{id:guid}", async (Guid id, OperatorActions actions, CancellationToken ct) =>
                await actions.GetDocumentAsync(id, ct) is { } document ? Results.Ok(document) : NotFound("The ledger has no such document."))
            .WithName("GetLedgerDocument")
            .WithSummary("A document as the ledger has it, with every attempt.")
            .Produces<LedgerDocumentDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/documents/{id:guid}/rerun", async (Guid id, ClaimsPrincipal user, OperatorActions actions, CancellationToken ct) =>
                ToResult(await actions.RerunAsync(id, Actor(user), ct)))
            .WithName("RerunDocument")
            .WithSummary("Sends one document through the stage it is waiting for.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapPost("/documents/{id:guid}/quarantine", QuarantineAsync)
            .WithName("QuarantineDocument")
            .WithSummary("Sets a document aside: file to quarantine/, ledger to QUARANTINED. A reason is required.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return api;
    }

    private static async Task<IResult> RedriveAsync(
        string queue, RedriveRequest request, ClaimsPrincipal user, OperatorActions actions, CancellationToken ct)
    {
        if (!TryParseQueue(queue, out var parsed))
        {
            return UnknownQueue(queue);
        }

        var errors = new Dictionary<string, string[]>();
        if (!string.Equals(request.Confirm, OperatorActions.RedriveConfirmation, StringComparison.Ordinal))
        {
            errors["confirm"] = [$"Type {OperatorActions.RedriveConfirmation} to confirm the redrive."];
        }

        if (request.RunId is null || request.RunId == Guid.Empty)
        {
            errors["runId"] = ["A run id (a new GUID per redrive) is required."];
        }

        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await actions.RedriveAsync(parsed, request.RunId!.Value, Actor(user), ct));
    }

    private static async Task<IResult> QuarantineAsync(
        Guid id, QuarantineRequest request, ClaimsPrincipal user, OperatorActions actions, CancellationToken ct)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > ReasonMaxLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["reason"] = [$"A reason of at most {ReasonMaxLength} characters is required."],
            });
        }

        return ToResult(await actions.QuarantineAsync(id, reason, Actor(user), ct));
    }

    private static IResult ToResult(OperatorResult result) => result.Outcome switch
    {
        OperatorOutcome.Done => Results.Ok(new { detail = result.Detail }),
        OperatorOutcome.NotFound => NotFound(result.Detail),
        _ => Results.Problem(title: "Not possible for this document", detail: result.Detail, statusCode: StatusCodes.Status409Conflict),
    };

    private static bool TryParseQueue(string value, out PipelineQueue queue) =>
        Enum.TryParse(value, ignoreCase: true, out queue) && Enum.IsDefined(queue) && !int.TryParse(value, out _);

    private static IResult UnknownQueue(string queue) =>
        NotFound($"'{queue}' is not a pipeline queue. Use 'ingest' or 'match'.");

    private static IResult NotFound(string detail) =>
        Results.Problem(title: "Not found", detail: detail, statusCode: StatusCodes.Status404NotFound);

    private static string Actor(ClaimsPrincipal user) =>
        user.FindFirstValue(JwtRegisteredClaimNames.Name) ?? user.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "operator";
}
