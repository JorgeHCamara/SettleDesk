using SettleDesk.Application.Observability;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Processing;

/// <summary>What the extract and match stages count, in one place so both use the same names and tags.</summary>
public static class PipelineMetrics
{
    public const string MeterName = MeterMetrics.MeterName;
    public const string IdempotencyRejectionsName = PipelineMetricNames.IdempotencyRejections;

    public const string OutcomeSucceeded = "succeeded";
    public const string OutcomeFailed = "failed";
    public const string OutcomeDuplicate = "duplicate";

    /// <summary>
    /// Reports the counters of a stage at zero. A worker calls this once when it starts, so the
    /// first failure is seen as a rise from 0 to 1 and not as a series that appears already at 1.
    /// </summary>
    public static void Declare(this IMetrics metrics, ProcessingStage stage)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        metrics.Count(PipelineMetricNames.DocumentsProcessed, [Stage(stage)], 0);
        metrics.Count(PipelineMetricNames.DocumentsFailed, [Stage(stage)], 0);
        metrics.Count(PipelineMetricNames.IdempotencyRejections, [Stage(stage)], 0);
    }

    /// <summary>A delivery was dropped because the same work was already done.</summary>
    public static void IdempotencyRejected(this IMetrics metrics, ProcessingStage stage)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        metrics.Count(PipelineMetricNames.IdempotencyRejections, [Stage(stage)]);
    }

    /// <summary>A stage is done with one delivery: counts it and records how long it took.</summary>
    public static void StageFinished(this IMetrics metrics, ProcessingStage stage, string outcome, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        if (outcome == OutcomeSucceeded)
        {
            metrics.Count(PipelineMetricNames.DocumentsProcessed, [Stage(stage)]);
        }
        else if (outcome == OutcomeFailed)
        {
            metrics.Count(PipelineMetricNames.DocumentsFailed, [Stage(stage)]);
        }

        metrics.RecordSeconds(
            PipelineMetricNames.StageDuration,
            duration.TotalSeconds,
            [Stage(stage), new KeyValuePair<string, string>(PipelineMetricNames.OutcomeTag, outcome)]);
    }

    private static KeyValuePair<string, string> Stage(ProcessingStage stage) =>
        new(PipelineMetricNames.StageTag, stage.ToString());
}
