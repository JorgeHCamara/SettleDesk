namespace SettleDesk.Application.Operations;

/// <summary>The two stages that are fed by a queue. Each has a dead-letter queue.</summary>
public enum PipelineQueue
{
    Ingest = 0,
    Match = 1,
}

/// <summary>A message taken from a dead-letter queue. It becomes visible again when the visibility time passes.</summary>
public sealed record DeadLetter(string MessageId, string ReceiptHandle, string Body, DateTimeOffset? SentAt);

/// <summary>Operator access to the pipeline queues. The workers do not use it; Lambda feeds them.</summary>
public interface IPipelineQueues
{
    string NameOf(PipelineQueue queue);

    string DeadLetterNameOf(PipelineQueue queue);

    /// <summary>Every message currently visible in the dead-letter queue, each hidden from other readers for <paramref name="visibility"/>.</summary>
    Task<IReadOnlyList<DeadLetter>> ReceiveDeadLettersAsync(
        PipelineQueue queue, TimeSpan visibility, int maxMessages, CancellationToken cancellationToken);

    Task DeleteDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken);

    /// <summary>Makes a received message visible again at once, for a reader that only looked.</summary>
    Task ReleaseDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken);

    Task SendAsync(PipelineQueue queue, string body, CancellationToken cancellationToken);
}

/// <summary>Whether Lambda is polling a queue. Pausing it is how a backlog is practised.</summary>
public sealed record ConsumerState(PipelineQueue Queue, bool Enabled, string State);

public interface IConsumerControl
{
    Task<IReadOnlyList<ConsumerState>> GetAsync(CancellationToken cancellationToken);

    Task SetEnabledAsync(PipelineQueue queue, bool enabled, CancellationToken cancellationToken);
}
