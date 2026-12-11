using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Operations;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Endpoints;

/// <summary>
/// The operator's tools under /api/admin: queue depths, the dead-letter queues, redrive,
/// rerun and quarantine. Operator role only; Traefik also checks the token at the edge.
/// The two endpoints that start work, redrive and rerun, need an Idempotency-Key header
/// (a GUID, new per click): the same key a second time does nothing and says so.
/// </summary>
internal static class AdminEndpoints
{
    public const int ReasonMaxLength = 300;
    public const string IdempotencyKeyHeader = "Idempotency-Key";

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
            .WithSummary("Moves every message back to its queue. Needs confirm 'REDRIVE' and an Idempotency-Key header (the run id); a key works once.")
            .Produces<RedriveResultDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapGet("/documents/{id:guid}", async (Guid id, OperatorActions actions, CancellationToken ct) =>
                await actions.GetDocumentAsync(id, ct) is { } document ? Results.Ok(document) : NotFound("The ledger has no such document."))
            .WithName("GetLedgerDocument")
            .WithSummary("A document as the ledger has it, with every attempt.")
            .Produces<LedgerDocumentDto>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        admin.MapPost("/documents/{id:guid}/rerun", RerunAsync)
            .WithName("RerunDocument")
            .WithSummary("Sends one document through the stage it is waiting for. Needs an Idempotency-Key header; a key works once per document.")
            .Produces<RerunResultDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapPost("/documents/{id:guid}/quarantine", QuarantineAsync)
            .WithName("QuarantineDocument")
            .WithSummary("Sets a document aside: file to quarantine/, ledger to QUARANTINED. A reason is required.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        admin.MapPost("/reconciliation/run", RunReconciliationAsync)
            .WithName("RunReconciliation")
            .WithSummary("Starts the reconciliation state machine now. Needs an Idempotency-Key header; a key starts one run.")
            .Produces<ReconciliationRunResultDto>(StatusCodes.Status202Accepted)
            .Produces<ReconciliationRunResultDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return api;
    }

    private static async Task<IResult> RunReconciliationAsync(
        HttpRequest http, IReconciliationTrigger trigger, CancellationToken ct)
    {
        if (!TryReadKey(http, out var runId))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [IdempotencyKeyHeader] = [KeyRequired] });
        }

        try
        {
            var result = await trigger.StartAsync(runId, ct);
            return result.AlreadyRun ? Results.Ok(result) : Results.Accepted(value: result);
        }
        catch (ReconciliationNotConfiguredException exception)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Reconciliation is not set up here",
                detail: exception.Message);
        }
    }

    private static async Task<IResult> RerunAsync(
        Guid id, HttpRequest http, ClaimsPrincipal user, OperatorActions actions, CancellationToken ct)
    {
        if (!TryReadKey(http, out var runId))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { [IdempotencyKeyHeader] = [KeyRequired] });
        }

        var result = await actions.RerunAsync(id, runId, Actor(user), ct);
        return result.Rerun is { } rerun ? Results.Ok(rerun) : ToResult(new OperatorResult(result.Outcome, result.Detail));
    }

    private static async Task<IResult> RedriveAsync(
        string queue, RedriveRequest request, HttpRequest http, ClaimsPrincipal user, OperatorActions actions, CancellationToken ct)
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

        if (!TryReadKey(http, out var runId))
        {
            errors[IdempotencyKeyHeader] = [KeyRequired];
        }

        return errors.Count > 0
            ? Results.ValidationProblem(errors)
            : Results.Ok(await actions.RedriveAsync(parsed, runId, Actor(user), ct));
    }

    private const string KeyRequired = "Send an Idempotency-Key header holding a new GUID for each redrive, rerun or reconciliation run. The same key again does nothing.";

    private static bool TryReadKey(HttpRequest request, out Guid key) =>
        Guid.TryParse(request.Headers[IdempotencyKeyHeader].ToString(), out key) && key != Guid.Empty;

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
