namespace SettleDesk.Contracts.Messages;

/// <summary>Sent to match-queue when a document has been extracted. The fields themselves stay in the ledger.</summary>
public sealed record DocumentExtractedMessage(
    Guid DocumentId,
    Guid SubmissionId,
    string Bucket,
    string ObjectKey,
    string ETag,
    DateTimeOffset ExtractedAt);
