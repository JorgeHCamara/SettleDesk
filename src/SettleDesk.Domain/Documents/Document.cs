using System.Diagnostics.CodeAnalysis;
using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Documents;

/// <summary>One uploaded file of a submission. The raw bytes live in object storage under <see cref="StorageKey"/>.</summary>
public sealed class Document
{
    public const int FileNameMaxLength = 255;
    public const int ContentTypeMaxLength = 100;
    public const int StorageKeyMaxLength = 512;
    public const string IncomingPrefix = "incoming/";

    private Document()
    {
        FileName = null!;
        ContentType = null!;
        StorageKey = null!;
    }

    internal Document(
        Guid id,
        Guid submissionId,
        string fileName,
        string contentType,
        long sizeBytes,
        Guid uploadedByUserId,
        DateTimeOffset uploadedAt)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        SubmissionId = Guard.NotEmpty(submissionId, nameof(SubmissionId));
        FileName = Guard.NotBlank(fileName, nameof(FileName), FileNameMaxLength);
        ContentType = Guard.NotBlank(contentType, nameof(ContentType), ContentTypeMaxLength);
        SizeBytes = sizeBytes > 0 ? sizeBytes : throw new DomainException($"{nameof(SizeBytes)} must be greater than zero.");
        UploadedByUserId = Guard.NotEmpty(uploadedByUserId, nameof(UploadedByUserId));
        UploadedAt = uploadedAt;
        StorageKey = BuildStorageKey(submissionId, id);
        Type = DocumentType.Unknown;
    }

    public Guid Id { get; private set; }

    public Guid SubmissionId { get; private set; }

    public string FileName { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public string StorageKey { get; private set; }

    public DocumentType Type { get; private set; }

    public Guid UploadedByUserId { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    /// <summary>
    /// Object key of a new upload. The ids are in the key so a worker that only sees the
    /// storage event can find the ledger item. The uploader's file name is never part of it.
    /// </summary>
    public static string BuildStorageKey(Guid submissionId, Guid documentId) =>
        $"{IncomingPrefix}{submissionId:D}/{documentId:D}.pdf";

    /// <summary>Reads the ids back out of a key made by <see cref="BuildStorageKey"/>.</summary>
    public static bool TryParseStorageKey(
        [NotNullWhen(true)] string? storageKey, out Guid submissionId, out Guid documentId)
    {
        submissionId = Guid.Empty;
        documentId = Guid.Empty;
        if (storageKey is null || !storageKey.StartsWith(IncomingPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = storageKey[IncomingPrefix.Length..].Split('/');
        return parts.Length == 2
            && parts[1].EndsWith(".pdf", StringComparison.Ordinal)
            && Guid.TryParseExact(parts[0], "D", out submissionId)
            && Guid.TryParseExact(parts[1][..^4], "D", out documentId)
            && submissionId != Guid.Empty
            && documentId != Guid.Empty;
    }
}
