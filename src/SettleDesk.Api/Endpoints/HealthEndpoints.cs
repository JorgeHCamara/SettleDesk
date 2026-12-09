using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace SettleDesk.Api.Endpoints;

internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    /// <summary>
    /// Maps liveness and readiness at <c>/health/*</c> (container checks) and at
    /// <c>/api/health/*</c> (through the front door, which only routes <c>/api</c> to the API).
    /// </summary>
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        foreach (var prefix in new[] { "/health", "/api/health" })
        {
            app.MapHealthChecks($"{prefix}/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
            app.MapHealthChecks($"{prefix}/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) })
                .AllowAnonymous();
        }

        return app;
    }
}
