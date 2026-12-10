using System.Text.Json;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Documents;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Submissions;

/// <summary>Joins what the relational store knows about a document with its ledger item.</summary>
public sealed class DocumentStatusReader(ISubmissionRepository submissions, ILedger ledger)
{
    public async Task<DocumentStatusDto?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await submissions.FindDocumentAsync(documentId, cancellationToken);
        return document is null
            ? null
            : ToDto(document, await ledger.GetAsync(documentId, cancellationToken));
    }

    public async Task<SubmissionDto?> GetSubmissionAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var submission = await submissions.FindAsync(submissionId, cancellationToken);
        if (submission is null)
        {
            return null;
        }

        var items = await ledger.GetManyAsync([.. submission.Documents.Select(d => d.Id)], cancellationToken);
        return new SubmissionDto(
            submission.Id,
            submission.ContractReference,
            submission.SubmittedAt,
            [.. submission.Documents.OrderBy(d => d.FileName, StringComparer.Ordinal).Select(d => ToDto(d, items.GetValueOrDefault(d.Id)))]);
    }

    private static DocumentStatusDto ToDto(Document document, LedgerItem? item) => new(
        document.Id,
        document.SubmissionId,
        document.FileName,
        document.SizeBytes,
        // No ledger item means the upload never got past the relational write.
        (item?.Status ?? LedgerStatus.NeedsAttention).ToWire(),
        document.UploadedAt,
        item?.UpdatedAt ?? document.UploadedAt,
        [.. (item?.Attempts ?? []).Select(a => new DocumentAttemptDto(a.At, a.Stage.ToString(), a.Outcome.ToString(), a.ReceiveCount, a.Error))],
        item?.ExtractionResultJson is { } json
            ? JsonSerializer.Deserialize<ExtractedDocument>(json, ExtractDocumentHandler.ResultJsonOptions)
            : null);
}
