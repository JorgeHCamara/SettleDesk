using FluentValidation;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Submissions;

public sealed record CreateSubmissionResult
{
    public Guid? SubmissionId { get; init; }

    public IReadOnlyDictionary<string, string[]> ValidationErrors { get; init; } = new Dictionary<string, string[]>();

    public bool Succeeded => SubmissionId is not null;
}

/// <summary>Object storage or the ledger did not take the upload. Nothing reached the pipeline for the failed file.</summary>
public sealed class DocumentIntakeException(string message, Exception innerException) : Exception(message, innerException);

/// <summary>
/// Accepts an upload: records the submission, writes a RECEIVED ledger item for each document,
/// then stores the file. The stored object is what starts the pipeline, so the ledger item
/// always exists before the extract worker can see the document.
/// </summary>
public sealed partial class CreateSubmissionHandler(
    IValidator<CreateSubmissionCommand> validator,
    ISubmissionRepository submissions,
    IDocumentStore documentStore,
    ILedger ledger,
    TimeProvider timeProvider,
    ILogger<CreateSubmissionHandler> logger)
{
    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();

    public async Task<CreateSubmissionResult> HandleAsync(CreateSubmissionCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return new CreateSubmissionResult { ValidationErrors = new Dictionary<string, string[]>(validation.ToDictionary()) };
        }

        for (var index = 0; index < command.Files.Count; index++)
        {
            if (!await StartsWithPdfMagicAsync(command.Files[index].Content, cancellationToken))
            {
                return new CreateSubmissionResult
                {
                    ValidationErrors = new Dictionary<string, string[]>
                    {
                        [$"Files[{index}]"] = [$"{command.Files[index].FileName} is not a PDF file."],
                    },
                };
            }
        }

        var now = timeProvider.GetUtcNow();
        var submission = new Submission(Guid.CreateVersion7(now), command.UserId, command.ContractReference, now);
        var uploads = command.Files
            .Select(file => (File: file, Document: submission.AddDocument(Guid.CreateVersion7(now), file.FileName, "application/pdf", file.Length)))
            .ToList();

        await submissions.AddAsync(submission, cancellationToken);

        foreach (var (file, document) in uploads)
        {
            await IntakeAsync(file, document, cancellationToken);
        }

        LogAccepted(logger, submission.Id, uploads.Count);
        return new CreateSubmissionResult { SubmissionId = submission.Id };
    }

    private async Task IntakeAsync(UploadedFile file, Document document, CancellationToken cancellationToken)
    {
        try
        {
            await ledger.CreateAsync(
                new LedgerItem
                {
                    DocumentId = document.Id,
                    SubmissionId = document.SubmissionId,
                    Status = LedgerStatus.Received,
                    Bucket = documentStore.Bucket,
                    StorageKey = document.StorageKey,
                    UpdatedAt = timeProvider.GetUtcNow(),
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new DocumentIntakeException($"The ledger did not accept {document.FileName}.", exception);
        }

        try
        {
            file.Content.Position = 0;
            await documentStore.SaveAsync(document.StorageKey, file.Content, document.ContentType, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = document.Id,
                    SubmissionId = document.SubmissionId,
                    NewStatus = LedgerStatus.NeedsAttention,
                    Attempt = new LedgerAttempt(
                        timeProvider.GetUtcNow(), ProcessingStage.Upload, AttemptOutcome.Failed, Error: "The file could not be stored."),
                },
                cancellationToken);
            throw new DocumentIntakeException($"Object storage did not accept {document.FileName}.", exception);
        }

        // The worker may already be extracting, so this only adds to the trail and leaves the status alone.
        await ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = document.Id,
                SubmissionId = document.SubmissionId,
                Attempt = new LedgerAttempt(timeProvider.GetUtcNow(), ProcessingStage.Upload, AttemptOutcome.Succeeded),
            },
            cancellationToken);
        LogStored(logger, document.Id, document.SubmissionId, document.FileName);
    }

    private static async Task<bool> StartsWithPdfMagicAsync(Stream content, CancellationToken cancellationToken)
    {
        var header = new byte[PdfMagic.Length];
        content.Position = 0;
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        content.Position = 0;
        return read == header.Length && header.AsSpan().SequenceEqual(PdfMagic);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Accepted submission {SubmissionId} with {DocumentCount} documents")]
    private static partial void LogAccepted(ILogger logger, Guid submissionId, int documentCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stored document {DocumentId} of submission {SubmissionId} as received: {FileName}")]
    private static partial void LogStored(ILogger logger, Guid documentId, Guid submissionId, string fileName);
}
