using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Documents;

/// <summary>One upload by a broker or forwarder: up to three documents for a shipment.</summary>
public sealed class Submission
{
    public const int MaxDocuments = 3;
    public const int ContractReferenceMaxLength = 32;

    private readonly List<Document> _documents = [];

    private Submission()
    {
    }

    public Submission(Guid id, Guid submittedByUserId, string? contractReference, DateTimeOffset submittedAt)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        SubmittedByUserId = Guard.NotEmpty(submittedByUserId, nameof(SubmittedByUserId));
        ContractReference = string.IsNullOrWhiteSpace(contractReference)
            ? null
            : Guard.NotBlank(contractReference, nameof(ContractReference), ContractReferenceMaxLength).ToUpperInvariant();
        SubmittedAt = submittedAt;
    }

    public Guid Id { get; private set; }

    public Guid SubmittedByUserId { get; private set; }

    /// <summary>What the uploader says the documents belong to. Optional; extraction reads the real reference.</summary>
    public string? ContractReference { get; private set; }

    public DateTimeOffset SubmittedAt { get; private set; }

    public IReadOnlyList<Document> Documents => _documents;

    public Document AddDocument(Guid documentId, string fileName, string contentType, long sizeBytes)
    {
        if (_documents.Count >= MaxDocuments)
        {
            throw new DomainException($"A submission holds at most {MaxDocuments} documents.");
        }

        if (_documents.Exists(d => d.Id == documentId))
        {
            throw new DomainException("A document can be added to a submission once.");
        }

        var document = new Document(documentId, Id, fileName, contentType, sizeBytes, SubmittedByUserId, SubmittedAt);
        _documents.Add(document);
        return document;
    }
}
