using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Operations;

/// <summary>Messages on one queue, as SQS reports them (approximate).</summary>
public sealed record QueueDepth(string Queue, bool IsDeadLetter, long Visible, long InFlight);

/// <summary>Depth of the pipeline queues and their dead-letter queues.</summary>
public interface IQueueStatistics
{
    Task<IReadOnlyList<QueueDepth>> GetAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Documents per ledger status, and since when the oldest unfinished document has been
/// waiting for each stage.
/// </summary>
public sealed record LedgerStatistics(
    IReadOnlyDictionary<LedgerStatus, long> ByStatus,
    DateTimeOffset? OldestWaitingForExtract,
    DateTimeOffset? OldestWaitingForMatch)
{
    /// <summary>
    /// SQS has no call that returns the age of the oldest message, and receiving a message to
    /// look at it would use up one of its deliveries. The ledger knows the same thing from the
    /// other side: a document that is RECEIVED or EXTRACTING is waiting on ingest-queue since
    /// its first entry, one that is EXTRACTED or MATCHING on match-queue since it was extracted.
    /// </summary>
    public static LedgerStatistics From(IEnumerable<LedgerItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var byStatus = Enum.GetValues<LedgerStatus>().ToDictionary(status => status, _ => 0L);
        DateTimeOffset? extract = null;
        DateTimeOffset? match = null;

        foreach (var item in items)
        {
            byStatus[item.Status]++;
            switch (item.Status)
            {
                case LedgerStatus.Received or LedgerStatus.Extracting:
                    extract = Earlier(extract, item.Attempts.Count > 0 ? item.Attempts.Min(a => a.At) : item.UpdatedAt);
                    break;
                case LedgerStatus.Extracted or LedgerStatus.Matching:
                    var extracted = item.Attempts
                        .Where(a => a is { Stage: ProcessingStage.Extract, Outcome: AttemptOutcome.Succeeded })
                        .Select(a => (DateTimeOffset?)a.At)
                        .Max();
                    match = Earlier(match, extracted ?? item.UpdatedAt);
                    break;
            }
        }

        return new LedgerStatistics(byStatus, extract, match);
    }

    private static DateTimeOffset Earlier(DateTimeOffset? current, DateTimeOffset candidate) =>
        current is { } value && value <= candidate ? value : candidate;
}

public interface ILedgerStatistics
{
    Task<LedgerStatistics> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Invoices per status and open discrepancies per type, by name.</summary>
public sealed record SettlementStatistics(
    IReadOnlyDictionary<string, long> InvoicesByStatus,
    IReadOnlyDictionary<string, long> OpenDiscrepanciesByType);

public interface ISettlementStatistics
{
    Task<SettlementStatistics> GetAsync(CancellationToken cancellationToken);
}
