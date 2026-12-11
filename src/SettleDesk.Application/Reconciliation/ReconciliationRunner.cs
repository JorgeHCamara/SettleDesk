using Microsoft.Extensions.Logging;
using SettleDesk.Application.Observability;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Reconciliation;

namespace SettleDesk.Application.Reconciliation;

/// <summary>Reads what a run compares: invoices, settlement lines, deliveries and the document ledger.</summary>
public interface IReconciliationSource
{
    Task<ReconciliationSnapshot> ReadAsync(CancellationToken cancellationToken);
}

public interface IReconciliationReportStore
{
    Task<ReconciliationReport?> FindByRunIdAsync(string runId, CancellationToken cancellationToken);

    /// <summary>False when another writer added a report with the same run id first.</summary>
    Task<bool> TryAddAsync(ReconciliationReport report, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ReconciliationReportSummaryDto>> ListAsync(int take, CancellationToken cancellationToken);

    Task<ReconciliationReportDto?> FindAsync(Guid reportId, CancellationToken cancellationToken);
}

/// <summary>Starts the reconciliation state machine outside its schedule.</summary>
public interface IReconciliationTrigger
{
    /// <summary>The same run id a second time starts nothing and answers AlreadyRun.</summary>
    Task<ReconciliationRunResultDto> StartAsync(Guid runId, CancellationToken cancellationToken);
}

/// <summary>No state machine is configured for this host, so there is nothing to start.</summary>
public sealed class ReconciliationNotConfiguredException()
    : InvalidOperationException("Reconciliation:StateMachineArn is not set. The reconciliation cannot be started from here.");

public static class ReconciliationMetricNames
{
    public const string Runs = "settledesk_reconciliation_runs";
    public const string OutcomeTag = "outcome";
}

/// <summary>
/// The three steps of the state machine. Each is safe to repeat with the same run id, because
/// the state machine retries a step that failed and cannot know how far it got.
/// </summary>
public sealed partial class ReconciliationRunner(
    IReconciliationSource source,
    IReconciliationReportStore reports,
    ReconciliationPolicy policy,
    IMetrics metrics,
    TimeProvider time,
    ILogger<ReconciliationRunner> logger)
{
    /// <summary>Compares everything and saves the findings on the run's report.</summary>
    public async Task<ReconcileResponse> ReconcileAsync(string runId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var report = await reports.FindByRunIdAsync(runId, cancellationToken);
        if (report is { ComparedAt: not null })
        {
            LogAlreadyCompared(logger, runId, report.LeftoverCount);
            return Response(report);
        }

        if (report is null)
        {
            report = new ReconciliationReport(Guid.NewGuid(), runId, time.GetUtcNow());
            if (!await reports.TryAddAsync(report, cancellationToken))
            {
                // Another delivery of the same step was faster. Its report is the report.
                report = await reports.FindByRunIdAsync(runId, cancellationToken)
                    ?? throw new InvalidOperationException($"Reconciliation run {runId} has no report after a duplicate insert.");
                if (report.ComparedAt is not null)
                {
                    return Response(report);
                }
            }
        }

        var snapshot = await source.ReadAsync(cancellationToken);
        var now = time.GetUtcNow();
        var leftovers = Reconciler.FindLeftovers(snapshot, now, policy);
        report.RecordFindings(snapshot, leftovers, now);
        await reports.SaveChangesAsync(cancellationToken);

        LogCompared(
            logger, runId, snapshot.Invoices.Count, snapshot.SettlementLines.Count, snapshot.Deliveries.Count,
            snapshot.Documents.Count, leftovers.Count);
        return Response(report);
    }

    /// <summary>Makes the run's report final.</summary>
    public async Task<ReconcileResponse> ReportAsync(string runId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var report = await reports.FindByRunIdAsync(runId, cancellationToken)
            ?? throw new InvalidOperationException($"Reconciliation run {runId} has no report to complete.");
        if (report.Status != ReconciliationStatus.Completed)
        {
            report.Complete(time.GetUtcNow());
            await reports.SaveChangesAsync(cancellationToken);
            metrics.Count(ReconciliationMetricNames.Runs, [new(ReconciliationMetricNames.OutcomeTag, "completed")]);
            LogCompleted(logger, runId, report.LeftoverCount);
        }

        return Response(report);
    }

    /// <summary>Records why a run stopped, on its report. Creates the report when the run failed before it had one.</summary>
    public async Task<ReconcileResponse> FailAsync(string runId, string? error, string? cause, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var reason = string.Join(": ", new[] { error, cause }.Where(part => !string.IsNullOrWhiteSpace(part)));
        var report = await reports.FindByRunIdAsync(runId, cancellationToken);
        if (report is null)
        {
            report = new ReconciliationReport(Guid.NewGuid(), runId, time.GetUtcNow());
            report.Fail(reason, time.GetUtcNow());
            if (!await reports.TryAddAsync(report, cancellationToken))
            {
                report = await reports.FindByRunIdAsync(runId, cancellationToken)
                    ?? throw new InvalidOperationException($"Reconciliation run {runId} has no report after a duplicate insert.");
            }
        }

        if (report.Status == ReconciliationStatus.Running)
        {
            report.Fail(reason, time.GetUtcNow());
            await reports.SaveChangesAsync(cancellationToken);
        }

        if (report.Status == ReconciliationStatus.Failed)
        {
            metrics.Count(ReconciliationMetricNames.Runs, [new(ReconciliationMetricNames.OutcomeTag, "failed")]);
            LogFailed(logger, runId, report.FailureReason);
        }

        return Response(report);
    }

    private static ReconcileResponse Response(ReconciliationReport report) =>
        new(report.RunId, report.Id, report.Status.ToString(), report.LeftoverCount);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Reconciliation {RunId} compared {Invoices} invoices, {SettlementLines} settlement lines, {Deliveries} deliveries and {Documents} documents: {Leftovers} leftover(s)")]
    private static partial void LogCompared(
        ILogger logger, string runId, int invoices, int settlementLines, int deliveries, int documents, int leftovers);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Reconciliation {RunId} was already compared ({Leftovers} leftover(s)); nothing compared again")]
    private static partial void LogAlreadyCompared(ILogger logger, string runId, int leftovers);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reconciliation {RunId} completed with {Leftovers} leftover(s)")]
    private static partial void LogCompleted(ILogger logger, string runId, int leftovers);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reconciliation {RunId} failed: {Reason}")]
    private static partial void LogFailed(ILogger logger, string runId, string? reason);
}
