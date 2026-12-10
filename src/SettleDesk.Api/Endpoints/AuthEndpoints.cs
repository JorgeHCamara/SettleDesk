using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using SettleDesk.Api.Auth;
using SettleDesk.Application.Auth;
using SettleDesk.Contracts.Auth;

namespace SettleDesk.Api.Endpoints;

internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapPost("/login", async (LoginRequest request, LoginHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(request, ct);
                return result.Outcome switch
                {
                    LoginOutcome.Success => Results.Ok(result.Response),
                    LoginOutcome.Invalid => Results.ValidationProblem(result.Errors.ToDictionary()),
                    _ => Results.Problem(
                        title: "Invalid credentials",
                        detail: "The email or password is not correct.",
                        statusCode: StatusCodes.Status401Unauthorized),
                };
            })
            .AllowAnonymous()
            .WithName("Login")
            .Produces<LoginResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        // Used by the Traefik forwardAuth example: 200 with identity headers for a valid token, 401 otherwise.
        group.MapGet("/verify", (ClaimsPrincipal user, HttpResponse response) =>
            {
                response.Headers["X-User-Id"] = user.FindFirstValue(JwtRegisteredClaimNames.Sub);
                response.Headers["X-User-Role"] = user.FindFirstValue(AuthConstants.RoleClaim);
                return Results.Ok();
            })
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithName("VerifyToken")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }
}
