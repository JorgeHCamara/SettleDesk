using SettleDesk.Application.Lab;

namespace SettleDesk.Api;

/// <summary>Thrown on purpose while the practice failure "bad deploy" is switched on.</summary>
public sealed class LabFaultException()
    : Exception("Practice failure: the bad-deploy flag is on, so this route throws. Turn it off on the Lab page or with make lab-reset.");

internal static class LabFaults
{
    /// <summary>Sign-in, health and the operator's own tools keep working, or the lab could not be switched off.</summary>
    private static readonly string[] Spared = ["/api/auth", "/api/admin", "/api/health", "/api/openapi"];

    /// <summary>
    /// Practice failure "bad deploy": while the flag is on, every business route under /api
    /// throws, the way a release with a broken dependency would. Only added when Lab:Enabled is true.
    /// </summary>
    public static IApplicationBuilder UseLabFaults(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments("/api", StringComparison.Ordinal)
                && !Spared.Any(prefix => path.StartsWithSegments(prefix, StringComparison.Ordinal))
                && (await context.RequestServices.GetRequiredService<ILabFlags>().CurrentAsync(context.RequestAborted)).ApiFault)
            {
                throw new LabFaultException();
            }

            await next(context);
        });
}
