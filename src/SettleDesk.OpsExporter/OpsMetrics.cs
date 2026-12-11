using System.Diagnostics.Metrics;
using SettleDesk.Application.Operations;
using SettleDesk.Domain.Processing;

namespace SettleDesk.OpsExporter;

/// <summary>
/// The gauges Prometheus scrapes from this service. Each reads the last <see cref="OpsSnapshot"/>.
/// </summary>
public sealed class OpsMetrics : IDisposable
{
    public const string MeterName = "SettleDesk.Ops";

    private readonly Meter _meter = new(MeterName);

    public OpsMetrics(OpsState state, TimeProvider timeProvider, Infrastructure.Aws.AwsOptions aws)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(aws);

        _meter.CreateObservableGauge(
            "settledesk_queue_depth",
            () => state.Current.Queues.Select(q => new Measurement<long>(q.Visible, QueueTags(q))),
            description: "Messages waiting on a queue (ApproximateNumberOfMessages). kind is main or dlq.");
        _meter.CreateObservableGauge(
            "settledesk_queue_in_flight",
            () => state.Current.Queues.Select(q => new Measurement<long>(q.InFlight, QueueTags(q))),
            description: "Messages a consumer has received and not yet deleted (ApproximateNumberOfMessagesNotVisible).");
        _meter.CreateObservableGauge(
            "settledesk_queue_oldest_message_age",
            () => OldestAges(state.Current.Ledger, timeProvider.GetUtcNow(), aws),
            unit: "s",
            description: "How long the oldest unfinished document has been waiting for the stage this queue feeds. Read from the ledger.");
        _meter.CreateObservableGauge(
            "settledesk_ledger_documents",
            () => (state.Current.Ledger?.ByStatus ?? new Dictionary<LedgerStatus, long>())
                .Select(pair => new Measurement<long>(pair.Value, new KeyValuePair<string, object?>("status", pair.Key.ToWire()))),
            description: "Documents in the processing ledger, by status.");
        _meter.CreateObservableGauge(
            "settledesk_invoices",
            () => (state.Current.Settlement?.InvoicesByStatus ?? new Dictionary<string, long>())
                .Select(pair => new Measurement<long>(pair.Value, new KeyValuePair<string, object?>("status", pair.Key))),
            description: "Invoices, by status.");
        _meter.CreateObservableGauge(
            "settledesk_discrepancies_open",
            () => (state.Current.Settlement?.OpenDiscrepanciesByType ?? new Dictionary<string, long>())
                .Select(pair => new Measurement<long>(pair.Value, new KeyValuePair<string, object?>("type", pair.Key))),
            description: "Open discrepancies, by type.");
        _meter.CreateObservableGauge(
            "settledesk_reconciliation_leftovers",
            () => state.Current.LastReconciliation is { } report
                ? [new Measurement<long>(report.LeftoverCount)]
                : Array.Empty<Measurement<long>>(),
            description: "Leftovers that still need a person, on the latest reconciliation report.");
        _meter.CreateObservableGauge(
            "settledesk_reconciliation_last_run_age",
            () => state.Current.LastReconciliation is { } report
                ? [new Measurement<double>(Math.Max(0, (timeProvider.GetUtcNow() - report.StartedAt).TotalSeconds))]
                : Array.Empty<Measurement<double>>(),
            unit: "s",
            description: "Time since the latest reconciliation run started. No value until a run exists.");
        _meter.CreateObservableGauge(
            "settledesk_reconciliation_last_run_failed",
            () => state.Current.LastReconciliation is { } report
                ? [new Measurement<long>(report.Status == "Failed" ? 1 : 0)]
                : Array.Empty<Measurement<long>>(),
            description: "1 when the latest reconciliation run failed, 0 otherwise.");
        _meter.CreateObservableGauge(
            "settledesk_ops_collection_success",
            () => state.Current.LastCollectionSucceeded ? 1 : 0,
            description: "1 when the last collection round read every source, 0 when it failed.");
        _meter.CreateObservableGauge(
            "settledesk_ops_last_success_age",
            () => state.Current.LastSuccess is { } last ? (timeProvider.GetUtcNow() - last).TotalSeconds : double.NaN,
            unit: "s",
            description: "Time since the last successful collection round.");
    }

    public void Dispose() => _meter.Dispose();

    private static KeyValuePair<string, object?>[] QueueTags(QueueDepth queue) =>
    [
        new("queue", queue.Queue),
        new("kind", queue.IsDeadLetter ? "dlq" : "main"),
    ];

    private static IEnumerable<Measurement<double>> OldestAges(LedgerStatistics? ledger, DateTimeOffset now, Infrastructure.Aws.AwsOptions aws)
    {
        if (ledger is null)
        {
            yield break;
        }

        yield return Age(ledger.OldestWaitingForExtract, aws.IngestQueueName);
        yield return Age(ledger.OldestWaitingForMatch, aws.MatchQueueName);

        Measurement<double> Age(DateTimeOffset? since, string queue) => new(
            since is { } value ? Math.Max(0, (now - value).TotalSeconds) : 0,
            new KeyValuePair<string, object?>("queue", queue));
    }
}
