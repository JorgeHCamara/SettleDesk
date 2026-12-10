using System.Diagnostics.Metrics;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Processing;

/// <summary>Counters of the pipeline workers. Exported in Phase 4; tests read them with a MeterListener.</summary>
public static class PipelineMetrics
{
    public const string MeterName = "SettleDesk.Pipeline";
    public const string IdempotencyRejectionsName = "settledesk_idempotency_rejections_total";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> IdempotencyRejections = Meter.CreateCounter<long>(
        IdempotencyRejectionsName, description: "Deliveries dropped because the same work was already done.");

    public static void IdempotencyRejected(ProcessingStage stage) =>
        IdempotencyRejections.Add(1, new KeyValuePair<string, object?>("stage", stage.ToString()));
}
