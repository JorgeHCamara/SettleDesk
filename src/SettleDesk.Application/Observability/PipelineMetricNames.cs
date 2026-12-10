namespace SettleDesk.Application.Observability;

/// <summary>
/// The pipeline's metric names as the code records them. Prometheus shows counters with a
/// <c>_total</c> suffix and the duration as <c>settledesk_stage_duration_seconds</c>.
/// </summary>
public static class PipelineMetricNames
{
    public const string DocumentsProcessed = "settledesk_documents_processed";
    public const string DocumentsFailed = "settledesk_documents_failed";
    public const string StageDuration = "settledesk_stage_duration";
    public const string IdempotencyRejections = "settledesk_idempotency_rejections_total";

    public const string StageTag = "stage";
    public const string OutcomeTag = "outcome";

    public static string? Describe(string name) => name switch
    {
        DocumentsProcessed => "Deliveries a stage finished without an error.",
        DocumentsFailed => "Deliveries a stage failed. The queue delivers them again, or moves them to the dead-letter queue.",
        StageDuration => "How long a stage worked on one delivery.",
        IdempotencyRejections => "Deliveries dropped because the same work was already done.",
        _ => null,
    };
}
