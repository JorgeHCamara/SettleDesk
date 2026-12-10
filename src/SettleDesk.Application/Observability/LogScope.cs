using Microsoft.Extensions.Logging;

namespace SettleDesk.Application.Observability;

/// <summary>
/// Puts the ids on every log line written while one document is handled, so the logs of the
/// API and of both workers can be found with one documentId.
/// </summary>
public static class LogScope
{
    public const string DocumentId = "DocumentId";
    public const string SubmissionId = "SubmissionId";

    public static IDisposable? ForDocument(this ILogger logger, Guid documentId, Guid submissionId)
    {
        ArgumentNullException.ThrowIfNull(logger);
        return logger.BeginScope(new Dictionary<string, object>
        {
            [DocumentId] = documentId,
            [SubmissionId] = submissionId,
        });
    }
}
