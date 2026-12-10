using Amazon.Runtime;

namespace SettleDesk.FailureInjector;

internal static class LabEndpoints
{
    public const string RoleHeader = "X-User-Role";
    public const string OperatorRole = "Operator";

    public static IEndpointRouteBuilder MapLabEndpoints(this IEndpointRouteBuilder app)
    {
        var lab = app.MapGroup("/lab-api").AddEndpointFilter(async (context, next) =>
            // Traefik sets the header from the API's answer to the token check, replacing anything the caller sent.
            string.Equals(context.HttpContext.Request.Headers[RoleHeader], OperatorRole, StringComparison.Ordinal)
                ? await next(context)
                : Results.Problem(title: "Operators only", statusCode: StatusCodes.Status403Forbidden));

        lab.MapGet("/state", (LabService service, CancellationToken ct) => service.GetStateAsync(ct));

        lab.MapPost("/failures/poison", async (PoisonRequest request, LabService service, CancellationToken ct) =>
            Results.Ok(await service.PoisonAsync(request.Count ?? 1, ct)));

        lab.MapPost("/failures/timeout", async (TimeoutRequest request, LabService service, CancellationToken ct) =>
            Results.Ok(await service.TimeoutAsync(
                request.Enabled, request.Seconds ?? LabService.DefaultDelaySeconds, request.Documents ?? 2, ct)));

        lab.MapPost("/failures/slow-sql", async (SlowSqlRequest request, LabService service, CancellationToken ct) =>
            Results.Ok(await service.SlowSqlAsync(request.Enabled, request.Milliseconds ?? LabService.DefaultSlowSqlMilliseconds, ct)));

        lab.MapPost("/failures/backlog", async (BacklogRequest request, LabService service, CancellationToken ct) =>
        {
            try
            {
                return Results.Ok(await service.BacklogAsync(request.Enabled, request.Documents ?? 5, ct));
            }
            catch (Exception exception) when (exception is AmazonServiceException or InvalidOperationException)
            {
                return Results.Problem(
                    title: "The consumer could not be paused or resumed",
                    detail: exception.Message,
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        lab.MapPost("/failures/duplicate", async (DuplicateRequest request, LabService service, CancellationToken ct) =>
            await service.DuplicateAsync(request.Count ?? LabService.DefaultDuplicates, ct) is { } result
                ? Results.Ok(result)
                : Results.Problem(
                    title: "The document did not complete in time",
                    detail: "The duplicate practice first sends one document through the pipeline. It did not reach COMPLETED within 90 seconds, so nothing was sent twice. Check that the workers are running.",
                    statusCode: StatusCodes.Status409Conflict));

        lab.MapPost("/failures/bad-deploy", async (BadDeployRequest request, LabService service, CancellationToken ct) =>
            Results.Ok(await service.BadDeployAsync(request.Enabled, ct)));

        lab.MapPost("/reset", async (LabService service, CancellationToken ct) => Results.Ok(await service.ResetAsync(ct)));

        return app;
    }
}
