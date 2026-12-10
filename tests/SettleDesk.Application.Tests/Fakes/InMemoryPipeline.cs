using System.Collections.Concurrent;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Testing;

/// <summary>In-memory ledger with the same create-or-update behaviour as the DynamoDB one.</summary>
public sealed class InMemoryLedger : ILedger
{
    private readonly ConcurrentDictionary<Guid, LedgerItem> _items = new();

    public bool FailWrites { get; set; }

    public Task<bool> CreateAsync(LedgerItem item, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        return Task.FromResult(_items.TryAdd(item.DocumentId, item));
    }

    public Task RecordAttemptAsync(LedgerUpdate update, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        _items.AddOrUpdate(
            update.DocumentId,
            _ => Apply(
                new LedgerItem
                {
                    DocumentId = update.DocumentId,
                    SubmissionId = update.SubmissionId,
                    Status = LedgerStatus.Received,
                    Bucket = string.Empty,
                    StorageKey = string.Empty,
                    UpdatedAt = DateTimeOffset.MinValue,
                },
                update),
            (_, existing) => Apply(existing, update));
        return Task.CompletedTask;
    }

    public Task<LedgerItem?> GetAsync(Guid documentId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.GetValueOrDefault(documentId));

    public Task<IReadOnlyDictionary<Guid, LedgerItem>> GetManyAsync(
        IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, LedgerItem>>(
            documentIds.Where(_items.ContainsKey).ToDictionary(id => id, id => _items[id]));

    public LedgerItem Single(Guid documentId) => _items[documentId];

    private static LedgerItem Apply(LedgerItem item, LedgerUpdate update) => item with
    {
        Status = update.NewStatus ?? item.Status,
        Bucket = item.Bucket.Length > 0 ? item.Bucket : update.Bucket ?? item.Bucket,
        StorageKey = item.StorageKey.Length > 0 ? item.StorageKey : update.StorageKey ?? item.StorageKey,
        UpdatedAt = update.Attempt?.At ?? item.UpdatedAt,
        Attempts = update.Attempt is null ? item.Attempts : [.. item.Attempts, update.Attempt],
        ExtractionResultJson = update.ExtractionResultJson ?? item.ExtractionResultJson,
        IdempotencyKey = update.IdempotencyKey ?? item.IdempotencyKey,
    };

    private void ThrowIfFailing()
    {
        if (FailWrites)
        {
            throw new InvalidOperationException("The ledger is unavailable (test).");
        }
    }
}

public sealed class InMemoryDocumentStore : IDocumentStore
{
    private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

    public string Bucket => "test-documents";

    public bool FailWrites { get; set; }

    public IReadOnlyCollection<string> Keys => [.. _objects.Keys];

    public async Task<StoredDocument> SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        if (FailWrites)
        {
            throw new InvalidOperationException("Object storage is unavailable (test).");
        }

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        _objects[storageKey] = buffer.ToArray();
        return new StoredDocument(Bucket, storageKey, ETagOf(storageKey));
    }

    public Task<DocumentContent> ReadAsync(string storageKey, CancellationToken cancellationToken) =>
        _objects.TryGetValue(storageKey, out var bytes)
            ? Task.FromResult(new DocumentContent(Bucket, storageKey, ETagOf(storageKey), bytes))
            : throw new KeyNotFoundException($"No object under {storageKey}.");

    public Task<bool> MoveAsync(string fromKey, string toKey, CancellationToken cancellationToken)
    {
        if (!_objects.TryRemove(fromKey, out var bytes))
        {
            return Task.FromResult(false);
        }

        _objects[toKey] = bytes;
        return Task.FromResult(true);
    }

    public void Put(string storageKey, byte[] bytes) => _objects[storageKey] = bytes;

    private static string ETagOf(string storageKey) => $"etag-{storageKey.Length}";
}

public sealed class RecordingExtractionPublisher : IExtractionPublisher
{
    private readonly ConcurrentQueue<DocumentExtractedMessage> _messages = new();

    public bool FailPublishes { get; set; }

    public IReadOnlyList<DocumentExtractedMessage> Messages => [.. _messages];

    public Task PublishAsync(DocumentExtractedMessage message, CancellationToken cancellationToken)
    {
        if (FailPublishes)
        {
            throw new InvalidOperationException("The queue is unavailable (test).");
        }

        _messages.Enqueue(message);
        return Task.CompletedTask;
    }
}

public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
