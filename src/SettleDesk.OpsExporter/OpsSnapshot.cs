using SettleDesk.Application.Operations;
using SettleDesk.Contracts.Reconciliation;

namespace SettleDesk.OpsExporter;

/// <summary>What the collector read last. The gauges report from here, so a scrape never waits for AWS or SQL.</summary>
public sealed record OpsSnapshot(
    IReadOnlyList<QueueDepth> Queues,
    LedgerStatistics? Ledger,
    SettlementStatistics? Settlement,
    ReconciliationReportSummaryDto? LastReconciliation,
    DateTimeOffset? LastSuccess,
    bool LastCollectionSucceeded)
{
    public static readonly OpsSnapshot Empty = new([], null, null, null, null, false);
}

/// <summary>Holds the current <see cref="OpsSnapshot"/>.</summary>
public sealed class OpsState
{
    private volatile OpsSnapshot _current = OpsSnapshot.Empty;

    public OpsSnapshot Current
    {
        get => _current;
        set => _current = value;
    }
}
