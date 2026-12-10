using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Processing;

/// <summary>Where a document is in the pipeline. Stored in the ledger in its wire form (for example NEEDS_ATTENTION).</summary>
public enum LedgerStatus
{
    Received = 0,
    Extracting = 1,
    Extracted = 2,
    Matching = 3,
    Completed = 4,
    NeedsAttention = 5,
    Quarantined = 6,
}

public static class LedgerStatusExtensions
{
    public static string ToWire(this LedgerStatus status) => status switch
    {
        LedgerStatus.Received => "RECEIVED",
        LedgerStatus.Extracting => "EXTRACTING",
        LedgerStatus.Extracted => "EXTRACTED",
        LedgerStatus.Matching => "MATCHING",
        LedgerStatus.Completed => "COMPLETED",
        LedgerStatus.NeedsAttention => "NEEDS_ATTENTION",
        LedgerStatus.Quarantined => "QUARANTINED",
        _ => throw new DomainException($"Unknown ledger status '{status}'."),
    };

    public static LedgerStatus ParseLedgerStatus(string wire) => wire switch
    {
        "RECEIVED" => LedgerStatus.Received,
        "EXTRACTING" => LedgerStatus.Extracting,
        "EXTRACTED" => LedgerStatus.Extracted,
        "MATCHING" => LedgerStatus.Matching,
        "COMPLETED" => LedgerStatus.Completed,
        "NEEDS_ATTENTION" => LedgerStatus.NeedsAttention,
        "QUARANTINED" => LedgerStatus.Quarantined,
        _ => throw new DomainException($"Unknown ledger status '{wire}'."),
    };
}
