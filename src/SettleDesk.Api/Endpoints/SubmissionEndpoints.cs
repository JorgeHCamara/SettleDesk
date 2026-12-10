using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using SettleDesk.Api.Auth;
using SettleDesk.Application.Submissions;
using SettleDesk.Contracts.Documents;
using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Endpoints;

internal static class SubmissionEndpoints
{
    /// <summary>Three documents of 10 MB plus the multipart framing.</summary>
    private const long MaxRequestBytes = 32 * 1024 * 1024;

    private static readonly string[] UploadRoles = [nameof(UserRole.Broker), nameof(UserRole.Forwarder)];

    public static IEndpointRouteBuilder MapSubmissionEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPost("/submissions", CreateAsync)
            .RequireAuthorization(policy => policy.RequireRole(UploadRoles))
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
            .WithTags("Submissions")
            .WithName("CreateSubmission")
            .WithSummary("Upload one to three PDF documents as multipart form files named 'files'.")
            .Accepts<IFormFileCollection>("multipart/form-data")
            .Produces<SubmissionDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/submissions/{id:guid}", async (Guid id, DocumentStatusReader reader, CancellationToken ct) =>
                await reader.GetSubmissionAsync(id, ct) is { } submission ? Results.Ok(submission) : NotFound("Submission"))
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithTags("Submissions")
            .WithName("GetSubmission")
            .Produces<SubmissionDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/documents/{id:guid}", async (Guid id, DocumentStatusReader reader, CancellationToken ct) =>
                await reader.GetDocumentAsync(id, ct) is { } document ? Results.Ok(document) : NotFound("Document"))
            .RequireAuthorization(AuthConstants.AnyRolePolicy)
            .WithTags("Documents")
            .WithName("GetDocument")
            .Produces<DocumentStatusDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return api;
    }

    private static async Task<IResult> CreateAsync(
        HttpRequest request,
        ClaimsPrincipal user,
        CreateSubmissionHandler handler,
        DocumentStatusReader reader,
        CancellationToken ct)
    {
        if (!request.HasFormContentType)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["Files"] = ["Send the documents as multipart/form-data files named 'files'."],
            });
        }

        // The form is read by hand: the route is called with a bearer token, never a cookie,
        // so the antiforgery check that comes with form binding has nothing to protect.
        var form = await request.ReadFormAsync(ct);
        var userId = Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)!);
        var streams = new List<Stream>();
        try
        {
            var files = new List<UploadedFile>();
            foreach (var file in form.Files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                files.Add(new UploadedFile(Path.GetFileName(file.FileName), file.Length, stream));
            }

            var result = await handler.HandleAsync(
                new CreateSubmissionCommand(userId, form["contractReference"].FirstOrDefault(), files), ct);
            if (!result.Succeeded)
            {
                return Results.ValidationProblem(result.ValidationErrors.ToDictionary());
            }

            var submission = await reader.GetSubmissionAsync(result.SubmissionId!.Value, ct);
            return Results.Created($"/api/submissions/{result.SubmissionId}", submission);
        }
        catch (DocumentIntakeException exception)
        {
            return Results.Problem(
                title: "The documents could not be stored",
                detail: exception.Message + " Try the upload again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    private static IResult NotFound(string what) =>
        Results.Problem(title: $"{what} not found", statusCode: StatusCodes.Status404NotFound);
}
