namespace SettleDesk.Application.Processing;

public sealed class PipelineOptions
{
    /// <summary>
    /// Deliveries a queue allows before it moves a message to its dead-letter queue. Must
    /// equal maxReceiveCount in the queue's redrive policy (3 everywhere, see ADR-0017).
    /// </summary>
    public int MaxReceiveCount { get; init; } = 3;
}
