using System.Text.Json;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Processing;

/// <summary>One delivery of a storage event for an object under incoming/.</summary>
public sealed record ExtractDocumentCommand(string Bucket, string ObjectKey, string? VersionOrETag, int ReceiveCount);

/// <summary>
/// The extract stage: read the file, extract its fields, write the ledger, hand over to matching.
/// A failure is recorded on the ledger and thrown again, so the queue redelivers the message
/// and moves it to the dead-letter queue after the last allowed delivery.
/// </summary>
public sealed partial class ExtractDocumentHandler(
    IDocumentStore documentStore,
    IDocumentExtractor extractor,
    ILedger ledger,
    IExtractionPublisher publisher,
    PipelineOptions options,
    TimeProvider timeProvider,
    ILogger<ExtractDocumentHandler> logger)
{
    public const int ErrorMaxLength = 500;

    public static readonly JsonSerializerOptions ResultJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(ExtractDocumentCommand command, CancellationToken cancellationToken)
    {
        if (!Document.TryParseStorageKey(command.ObjectKey, out var submissionId, out var documentId))
        {
            // Not an upload made by the API. Redelivering would never help, so it is dropped.
            LogIgnoredKey(logger, command.ObjectKey);
            return;
        }

        await ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                NewStatus = LedgerStatus.Extracting,
                Bucket = command.Bucket,
                StorageKey = command.ObjectKey,
            },
            cancellationToken);

        try
        {
            var content = await documentStore.ReadAsync(command.ObjectKey, cancellationToken);
            var extracted = await extractor.ExtractAsync(content, cancellationToken);
            var extractedAt = timeProvider.GetUtcNow();

            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = documentId,
                    SubmissionId = submissionId,
                    NewStatus = LedgerStatus.Extracted,
                    ExtractionResultJson = JsonSerializer.Serialize(extracted, ResultJsonOptions),
                    IdempotencyKey = IdempotencyKey.Compute(
                        command.Bucket, command.ObjectKey, command.VersionOrETag ?? content.ETag, ProcessingStage.Extract),
                    Attempt = new LedgerAttempt(extractedAt, ProcessingStage.Extract, AttemptOutcome.Succeeded, command.ReceiveCount),
                },
                cancellationToken);

            await publisher.PublishAsync(
                new DocumentExtractedMessage(documentId, submissionId, command.Bucket, command.ObjectKey, content.ETag, extractedAt),
                cancellationToken);

            LogExtracted(logger, documentId, extracted.DocumentType, extracted.DocumentReference, command.ReceiveCount);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var isLastDelivery = command.ReceiveCount >= options.MaxReceiveCount;
            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = documentId,
                    SubmissionId = submissionId,
                    NewStatus = isLastDelivery ? LedgerStatus.NeedsAttention : null,
                    Attempt = new LedgerAttempt(
                        timeProvider.GetUtcNow(),
                        ProcessingStage.Extract,
                        AttemptOutcome.Failed,
                        command.ReceiveCount,
                        Describe(exception)),
                },
                cancellationToken);

            LogFailed(logger, exception, documentId, command.ReceiveCount, options.MaxReceiveCount);
            throw;
        }
    }

    private static string Describe(Exception exception)
    {
        var message = $"{exception.GetType().Name}: {exception.Message}";
        return message.Length <= ErrorMaxLength ? message : message[..ErrorMaxLength];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored storage event for key {ObjectKey}: not a document upload")]
    private static partial void LogIgnoredKey(ILogger logger, string objectKey);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracted document {DocumentId} as {DocumentType} {DocumentReference} on delivery {ReceiveCount}")]
    private static partial void LogExtracted(ILogger logger, Guid documentId, string documentType, string documentReference, int receiveCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Extraction of document {DocumentId} failed on delivery {ReceiveCount} of {MaxReceiveCount}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid documentId, int receiveCount, int maxReceiveCount);
}
