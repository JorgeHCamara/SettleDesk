using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Processing;

public enum IdempotencyClaim
{
    /// <summary>This caller owns the work and must call Complete or Release.</summary>
    Acquired = 0,

    /// <summary>The work was already finished by an earlier delivery. Do nothing and report success.</summary>
    AlreadyCompleted = 1,

    /// <summary>Another delivery is doing the work right now. Let the queue deliver again later.</summary>
    InProgress = 2,
}

/// <summary>
/// One record per unit of work, written with a conditional put before the work starts.
/// Records expire through a TTL. DynamoDB today; see <see cref="ILedger"/> on swapping the store.
/// </summary>
public interface IIdempotencyStore
{
    Task<IdempotencyClaim> TryBeginAsync(string key, ProcessingStage stage, Guid documentId, CancellationToken cancellationToken);

    /// <summary>Marks the work as finished, so later deliveries are rejected until the record expires.</summary>
    Task CompleteAsync(string key, CancellationToken cancellationToken);

    /// <summary>Gives the claim back after a failure, so the next delivery can try again.</summary>
    Task ReleaseAsync(string key, CancellationToken cancellationToken);
}

/// <summary>Thrown when the same work is being done by another delivery. The message goes back to the queue; nothing is recorded.</summary>
public sealed class WorkInProgressException(string key)
    : Exception($"Work for idempotency key {key} is in progress in another delivery.");
