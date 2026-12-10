namespace SettleDesk.Contracts.Documents;

/// <summary>A document with its pipeline status, attempt trail and extracted fields.</summary>
public sealed record DocumentStatusDto(
    Guid DocumentId,
    Guid SubmissionId,
    string FileName,
    long SizeBytes,
    string Status,
    DateTimeOffset UploadedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<DocumentAttemptDto> Attempts,
    ExtractedDocument? Extraction);

public sealed record DocumentAttemptDto(
    DateTimeOffset At,
    string Stage,
    string Outcome,
    int? ReceiveCount,
    string? Error);

public sealed record SubmissionDto(
    Guid SubmissionId,
    string? ContractReference,
    DateTimeOffset SubmittedAt,
    IReadOnlyList<DocumentStatusDto> Documents);
