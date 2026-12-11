using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Processing;

/// <summary>
/// The processing ledger: one item per document with its status and attempt trail.
/// DynamoDB today. Everything goes through this interface so another document store
/// (MongoDB, for example) could replace it without touching the callers.
/// </summary>
public interface ILedger
{
    /// <summary>Creates the item for a new upload. Returns false when the document already has one.</summary>
    Task<bool> CreateAsync(LedgerItem item, CancellationToken cancellationToken);

    /// <summary>Updates the item, creating it when missing: appends the attempt, moves the status, stores the result.</summary>
    Task RecordAttemptAsync(LedgerUpdate update, CancellationToken cancellationToken);

    Task<LedgerItem?> GetAsync(Guid documentId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, LedgerItem>> GetManyAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken);
}

/// <summary>Reads every ledger item. For the ops statistics and the nightly reconciliation, not for requests.</summary>
public interface ILedgerScan
{
    /// <summary>Status, times and attempts of every document. The extraction result is not read.</summary>
    Task<IReadOnlyList<LedgerItem>> ListAsync(CancellationToken cancellationToken);
}

public sealed record LedgerItem
{
    public required Guid DocumentId { get; init; }

    public required Guid SubmissionId { get; init; }

    public required LedgerStatus Status { get; init; }

    public required string Bucket { get; init; }

    public required string StorageKey { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public IReadOnlyList<LedgerAttempt> Attempts { get; init; } = [];

    /// <summary>The extracted fields as JSON, once extraction has succeeded.</summary>
    public string? ExtractionResultJson { get; init; }

    /// <summary>Idempotency key of the latest stage that finished.</summary>
    public string? IdempotencyKey { get; init; }
}

public sealed record LedgerAttempt(
    DateTimeOffset At,
    ProcessingStage Stage,
    AttemptOutcome Outcome,
    int? ReceiveCount = null,
    string? Error = null,
    string? Note = null);

public sealed record LedgerUpdate
{
    public required Guid DocumentId { get; init; }

    /// <summary>Used when the item has to be created by this update (the upload's own write was lost).</summary>
    public required Guid SubmissionId { get; init; }

    /// <summary>Null changes the status without adding to the trail (the start of a stage).</summary>
    public LedgerAttempt? Attempt { get; init; }

    /// <summary>Null leaves the status as it is.</summary>
    public LedgerStatus? NewStatus { get; init; }

    public string? Bucket { get; init; }

    public string? StorageKey { get; init; }

    public string? ExtractionResultJson { get; init; }

    public string? IdempotencyKey { get; init; }
}
