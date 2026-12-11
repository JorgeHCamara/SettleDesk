using SettleDesk.Application.Operations;
using SettleDesk.Application.Reconciliation;

namespace SettleDesk.OpsExporter;

/// <summary>
/// Reads queue depths, ledger counts and settlement counts every <c>Ops:IntervalSeconds</c>
/// (15 by default). A failed round keeps the last good numbers and reports itself through
/// <c>settledesk_ops_collection_success</c>.
/// </summary>
public sealed partial class OpsCollector(
    IServiceScopeFactory scopes,
    OpsState state,
    TimeProvider timeProvider,
    IConfiguration configuration,
    ILogger<OpsCollector> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(configuration.GetValue("Ops:IntervalSeconds", 15));
        using var timer = new PeriodicTimer(interval, timeProvider);
        do
        {
            await CollectAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task CollectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var queues = await scope.ServiceProvider.GetRequiredService<IQueueStatistics>().GetAsync(cancellationToken);
            var ledger = await scope.ServiceProvider.GetRequiredService<ILedgerStatistics>().GetAsync(cancellationToken);
            var settlement = await scope.ServiceProvider.GetRequiredService<ISettlementStatistics>().GetAsync(cancellationToken);
            var reports = await scope.ServiceProvider.GetRequiredService<IReconciliationReportStore>().ListAsync(1, cancellationToken);
            state.Current = new OpsSnapshot(queues, ledger, settlement, reports.FirstOrDefault(), timeProvider.GetUtcNow(), true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Whatever failed, the exporter keeps running and says so in its own gauge.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailed(logger, exception);
            state.Current = state.Current with { LastCollectionSucceeded = false };
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Collecting the operations numbers failed; the last good values stay")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
