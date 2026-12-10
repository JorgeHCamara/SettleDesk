namespace SettleDesk.Contracts.Messages;

/// <summary>
/// Sent to match-queue when a document has been extracted. The fields themselves stay in the ledger.
/// <paramref name="TraceParent"/> is the W3C trace context of the extraction, so matching continues the same trace.
/// </summary>
public sealed record DocumentExtractedMessage(
    Guid DocumentId,
    Guid SubmissionId,
    string Bucket,
    string ObjectKey,
    string ETag,
    DateTimeOffset ExtractedAt,
    string? TraceParent = null);
