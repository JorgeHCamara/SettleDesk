using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Observability;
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
    IIdempotencyStore idempotency,
    IExtractionPublisher publisher,
    IMetrics metrics,
    ILabFlags lab,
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

        using var scope = logger.ForDocument(documentId, submissionId);
        var started = timeProvider.GetTimestamp();
        string? claimedKey = null;
        try
        {
            var content = await documentStore.ReadAsync(command.ObjectKey, cancellationToken);
            var key = IdempotencyKey.Compute(
                command.Bucket, command.ObjectKey, command.VersionOrETag ?? content.ETag, ProcessingStage.Extract);

            // The claim comes before any write, so a duplicate delivery changes nothing at all.
            switch (await idempotency.TryBeginAsync(key, ProcessingStage.Extract, documentId, cancellationToken))
            {
                case IdempotencyClaim.AlreadyCompleted:
                    metrics.IdempotencyRejected(ProcessingStage.Extract);
                    metrics.StageFinished(ProcessingStage.Extract, PipelineMetrics.OutcomeDuplicate, timeProvider.GetElapsedTime(started));
                    LogDuplicate(logger, documentId, command.ReceiveCount);
                    return;
                case IdempotencyClaim.InProgress:
                    throw new WorkInProgressException(key);
            }

            claimedKey = key;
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

            // Practice failure "Lambda timeout": the stage waits past the function's deadline.
            if ((await lab.CurrentAsync(cancellationToken)).ExtractDelaySeconds is > 0 and var delaySeconds)
            {
                LogLabDelay(logger, documentId, delaySeconds);
                await Task.Delay(TimeSpan.FromSeconds(delaySeconds), timeProvider, cancellationToken);
            }

            var extracted = await extractor.ExtractAsync(content, cancellationToken);
            var extractedAt = timeProvider.GetUtcNow();

            await ledger.RecordAttemptAsync(
                new LedgerUpdate
                {
                    DocumentId = documentId,
                    SubmissionId = submissionId,
                    NewStatus = LedgerStatus.Extracted,
                    ExtractionResultJson = JsonSerializer.Serialize(extracted, ResultJsonOptions),
                    IdempotencyKey = key,
                    Attempt = new LedgerAttempt(extractedAt, ProcessingStage.Extract, AttemptOutcome.Succeeded, command.ReceiveCount),
                },
                cancellationToken);

            await publisher.PublishAsync(
                new DocumentExtractedMessage(
                    documentId, submissionId, command.Bucket, command.ObjectKey, content.ETag, extractedAt, Activity.Current?.Id),
                cancellationToken);

            await idempotency.CompleteAsync(key, cancellationToken);
            metrics.StageFinished(ProcessingStage.Extract, PipelineMetrics.OutcomeSucceeded, timeProvider.GetElapsedTime(started));
            LogExtracted(logger, documentId, extracted.DocumentType, extracted.DocumentReference, command.ReceiveCount);
        }
        catch (Exception exception) when (exception is not WorkInProgressException)
        {
            // The worker cancels a little before the function times out. That is a failed attempt
            // like any other, and it is recorded on a token of its own because the caller's is spent.
            using var recording = StageDeadline.ForRecording(exception, cancellationToken);
            cancellationToken = recording.Token;
            metrics.StageFinished(ProcessingStage.Extract, PipelineMetrics.OutcomeFailed, timeProvider.GetElapsedTime(started));
            if (claimedKey is not null)
            {
                await idempotency.ReleaseAsync(claimedKey, cancellationToken);
            }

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
                        StageDeadline.Describe(exception, ErrorMaxLength)),
                },
                cancellationToken);

            LogFailed(logger, exception, documentId, command.ReceiveCount, options.MaxReceiveCount);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored storage event for key {ObjectKey}: not a document upload")]
    private static partial void LogIgnoredKey(ILogger logger, string objectKey);

    [LoggerMessage(Level = LogLevel.Information, Message = "Duplicate delivery {ReceiveCount} for document {DocumentId} dropped: extraction already done")]
    private static partial void LogDuplicate(ILogger logger, Guid documentId, int receiveCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracted document {DocumentId} as {DocumentType} {DocumentReference} on delivery {ReceiveCount}")]
    private static partial void LogExtracted(ILogger logger, Guid documentId, string documentType, string documentReference, int receiveCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Practice failure: extraction of document {DocumentId} is delayed by {DelaySeconds} s")]
    private static partial void LogLabDelay(ILogger logger, Guid documentId, int delaySeconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "Extraction of document {DocumentId} failed on delivery {ReceiveCount} of {MaxReceiveCount}")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid documentId, int receiveCount, int maxReceiveCount);
}
