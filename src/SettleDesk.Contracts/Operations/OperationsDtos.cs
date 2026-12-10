namespace SettleDesk.Contracts.Operations;

public sealed record QueueDepthDto(string Queue, bool IsDeadLetter, long Visible, long InFlight);

/// <summary>One message in a dead-letter queue, with what the ledger knows about its document.</summary>
public sealed record DeadLetterDto(
    string MessageId,
    string Queue,
    Guid? DocumentId,
    Guid? SubmissionId,
    string? StorageKey,
    DateTimeOffset? SentAt,
    string? LedgerStatus,
    string? LastError);

/// <summary>The confirmation must be the word REDRIVE. The run id makes a repeated request a no-op.</summary>
public sealed record RedriveRequest(string? Confirm, Guid? RunId);

public sealed record RedriveResultDto(Guid RunId, string Queue, int Moved, bool AlreadyRun);

public sealed record QuarantineRequest(string? Reason);

public sealed record LedgerAttemptDto(
    DateTimeOffset At, string Stage, string Outcome, int? ReceiveCount, string? Error, string? Note);

/// <summary>A document as the ledger has it, for the operator's attempts timeline.</summary>
public sealed record LedgerDocumentDto(
    Guid DocumentId,
    Guid SubmissionId,
    string Status,
    string StorageKey,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<LedgerAttemptDto> Attempts);
