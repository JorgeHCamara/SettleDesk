using SettleDesk.Application.Lab;
using SettleDesk.Application.Operations;

namespace SettleDesk.Testing;

public sealed class SwitchableLabFlags : ILabFlags
{
    public LabFlags Flags { get; set; } = LabFlags.Off;

    public ValueTask<LabFlags> CurrentAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Flags);
}

/// <summary>Two queues and their dead-letter queues in memory. A received message is hidden until released.</summary>
public sealed class InMemoryPipelineQueues : IPipelineQueues
{
    private readonly Dictionary<PipelineQueue, List<DeadLetter>> _deadLetters = new()
    {
        [PipelineQueue.Ingest] = [],
        [PipelineQueue.Match] = [],
    };

    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);

    public Dictionary<PipelineQueue, List<string>> Sent { get; } = new()
    {
        [PipelineQueue.Ingest] = [],
        [PipelineQueue.Match] = [],
    };

    /// <summary>Makes the n-th send throw, to practise a redrive that stops half way.</summary>
    public int? FailOnSend { get; set; }

    public string NameOf(PipelineQueue queue) => queue == PipelineQueue.Ingest ? "ingest-queue" : "match-queue";

    public string DeadLetterNameOf(PipelineQueue queue) => queue == PipelineQueue.Ingest ? "ingest-dlq" : "match-dlq";

    public void AddDeadLetter(PipelineQueue queue, string body) =>
        _deadLetters[queue].Add(new DeadLetter(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"), body, DateTimeOffset.UnixEpoch));

    public int DeadLetterCount(PipelineQueue queue) => _deadLetters[queue].Count;

    public int HiddenCount => _hidden.Count;

    public Task<IReadOnlyList<DeadLetter>> ReceiveDeadLettersAsync(
        PipelineQueue queue, TimeSpan visibility, int maxMessages, CancellationToken cancellationToken)
    {
        var visible = _deadLetters[queue].Where(letter => !_hidden.Contains(letter.ReceiptHandle)).Take(maxMessages).ToList();
        foreach (var letter in visible)
        {
            _hidden.Add(letter.ReceiptHandle);
        }

        return Task.FromResult<IReadOnlyList<DeadLetter>>(visible);
    }

    public Task DeleteDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken)
    {
        _deadLetters[queue].RemoveAll(letter => letter.ReceiptHandle == receiptHandle);
        _hidden.Remove(receiptHandle);
        return Task.CompletedTask;
    }

    public Task ReleaseDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken)
    {
        _hidden.Remove(receiptHandle);
        return Task.CompletedTask;
    }

    public Task SendAsync(PipelineQueue queue, string body, CancellationToken cancellationToken)
    {
        if (FailOnSend is { } failOn && Sent.Values.Sum(list => list.Count) + 1 == failOn)
        {
            FailOnSend = null;
            throw new InvalidOperationException("The queue is unavailable (test).");
        }

        Sent[queue].Add(body);
        return Task.CompletedTask;
    }

    /// <summary>Everything hidden becomes visible, as when the visibility timeout passes.</summary>
    public void ExpireVisibility() => _hidden.Clear();
}
