namespace SettleDesk.Application.Documents;

/// <summary>Object storage for the raw document files (S3 in every environment).</summary>
public interface IDocumentStore
{
    /// <summary>The bucket this store writes to. Part of the ledger item and of idempotency keys.</summary>
    string Bucket { get; }

    Task<StoredDocument> SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken);

    Task<DocumentContent> ReadAsync(string storageKey, CancellationToken cancellationToken);
}

public sealed record StoredDocument(string Bucket, string StorageKey, string ETag);

public sealed record DocumentContent(string Bucket, string StorageKey, string ETag, ReadOnlyMemory<byte> Bytes);
