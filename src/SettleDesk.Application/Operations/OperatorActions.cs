using System.Text.Json;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using SettleDesk.Contracts.Operations;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Operations;

public enum OperatorOutcome
{
    Done = 0,
    NotFound = 1,
    Conflict = 2,
}

public sealed record OperatorResult(OperatorOutcome Outcome, string Detail)
{
    public static OperatorResult Done(string detail) => new(OperatorOutcome.Done, detail);
}

/// <summary>A rerun's outcome. <see cref="Rerun"/> is set when the document could be rerun, now or by an earlier request with the same run id.</summary>
public sealed record RerunResult(OperatorOutcome Outcome, string Detail, RerunResultDto? Rerun = null);

/// <summary>
/// What an operator can do to a document that is stuck: look at the dead-letter queues, send
/// their messages back (redrive), send one document through its stage again (rerun), or set a
/// document aside (quarantine). Every action is written to the document's attempt trail.
/// None of them can create a second invoice: the stages claim an idempotency key before they work.
/// </summary>
public sealed partial class OperatorActions(
    IPipelineQueues queues,
    ILedger ledger,
    IIdempotencyStore idempotency,
    IDocumentStore documents,
    TimeProvider timeProvider,
    ILogger<OperatorActions> logger)
{
    public const string RedriveConfirmation = "REDRIVE";
    public const string IncomingPrefix = "incoming/";
    public const string QuarantinePrefix = "quarantine/";

    private const int MaxMessages = 500;
    private static readonly TimeSpan LookVisibility = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MoveVisibility = TimeSpan.FromSeconds(60);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>The messages in a dead-letter queue. They are only looked at and stay where they are.</summary>
    public async Task<IReadOnlyList<DeadLetterDto>> BrowseAsync(PipelineQueue queue, CancellationToken cancellationToken)
    {
        var letters = await queues.ReceiveDeadLettersAsync(queue, LookVisibility, MaxMessages, cancellationToken);
        try
        {
            var parsed = letters.Select(letter => (Letter: letter, Reference: Parse(queue, letter.Body))).ToList();
            var items = await ledger.GetManyAsync(
                [.. parsed.Where(p => p.Reference is not null).Select(p => p.Reference!.DocumentId).Distinct()], cancellationToken);

            return
            [
                .. parsed
                    .OrderBy(p => p.Letter.SentAt)
                    .Select(p =>
                    {
                        var item = p.Reference is { } reference ? items.GetValueOrDefault(reference.DocumentId) : null;
                        return new DeadLetterDto(
                            p.Letter.MessageId,
                            queues.DeadLetterNameOf(queue),
                            p.Reference?.DocumentId,
                            p.Reference?.SubmissionId,
                            p.Reference?.StorageKey,
                            p.Letter.SentAt,
                            item?.Status.ToWire(),
                            item?.Attempts.LastOrDefault(a => a.Outcome == AttemptOutcome.Failed)?.Error);
                    }),
            ];
        }
        finally
        {
            foreach (var letter in letters)
            {
                await queues.ReleaseDeadLetterAsync(queue, letter.ReceiptHandle, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Moves every message of the dead-letter queue back to its queue. A run id is used once:
    /// the same request sent again (a second click, a retry after a timeout) moves nothing.
    /// </summary>
    public async Task<RedriveResultDto> RedriveAsync(PipelineQueue queue, Guid runId, string actor, CancellationToken cancellationToken)
    {
        var deadLetterQueue = queues.DeadLetterNameOf(queue);
        var claimKey = $"redrive:{deadLetterQueue}:{runId:D}";
        if (await idempotency.TryBeginAsync(claimKey, ProcessingStage.Redrive, Guid.Empty, cancellationToken) != IdempotencyClaim.Acquired)
        {
            LogRedriveRepeated(logger, runId, deadLetterQueue);
            return new RedriveResultDto(runId, deadLetterQueue, 0, AlreadyRun: true);
        }

        var moved = 0;
        try
        {
            foreach (var letter in await queues.ReceiveDeadLettersAsync(queue, MoveVisibility, MaxMessages, cancellationToken))
            {
                // Send first, delete second: if this stops in between, the message exists twice
                // and the stage's idempotency key drops the second one.
                await queues.SendAsync(queue, letter.Body, cancellationToken);
                await queues.DeleteDeadLetterAsync(queue, letter.ReceiptHandle, cancellationToken);
                moved++;

                if (Parse(queue, letter.Body) is { } reference)
                {
                    var item = await ledger.GetAsync(reference.DocumentId, cancellationToken);
                    await RecordAsync(
                        reference.DocumentId,
                        reference.SubmissionId,
                        ProcessingStage.Redrive,
                        StuckAfterFailure(item) ? WaitingStatus(queue) : null,
                        $"Redrive run {runId:D} by {actor}: {deadLetterQueue} to {queues.NameOf(queue)}.",
                        cancellationToken);
                }
            }

            await idempotency.CompleteAsync(claimKey, cancellationToken);
        }
        catch
        {
            // Not finished: the same run id may be used again for what is left.
            await idempotency.ReleaseAsync(claimKey, CancellationToken.None);
            throw;
        }

        LogRedrive(logger, runId, deadLetterQueue, moved, actor);
        return new RedriveResultDto(runId, deadLetterQueue, moved, AlreadyRun: false);
    }

    /// <summary>
    /// Sends one document through the stage it is waiting for, and takes its message out of the
    /// dead-letter queues. A run id is used once per document: the same request sent again (a
    /// second click, a retry after a timeout, a script run twice) sends nothing and writes
    /// nothing, and answers with what the first one did.
    /// </summary>
    public async Task<RerunResult> RerunAsync(Guid documentId, Guid runId, string actor, CancellationToken cancellationToken)
    {
        var item = await ledger.GetAsync(documentId, cancellationToken);
        if (item is null)
        {
            return new RerunResult(OperatorOutcome.NotFound, "The ledger has no such document.");
        }

        if (item.Status == LedgerStatus.Quarantined)
        {
            return new RerunResult(OperatorOutcome.Conflict, "The document is quarantined and is not processed again.");
        }

        // Claimed before anything is sent or deleted, so two requests with one run id cannot both act.
        var claimKey = $"rerun:{documentId:D}:{runId:D}";
        if (await idempotency.TryBeginAsync(claimKey, ProcessingStage.Rerun, documentId, cancellationToken) != IdempotencyClaim.Acquired)
        {
            LogRerunRepeated(logger, runId, documentId);
            var firstNote = item.Attempts
                .LastOrDefault(a => a.Stage == ProcessingStage.Rerun && a.Note?.StartsWith(RerunMarker(runId), StringComparison.Ordinal) == true)?.Note;
            var sentTo = firstNote is null
                ? null
                : Enum.GetValues<PipelineQueue>().Select(queues.NameOf).FirstOrDefault(name => firstNote.EndsWith($"sent to {name}.", StringComparison.Ordinal));
            var repeated = sentTo is null
                ? "This rerun is already being carried out. Nothing more was sent."
                : $"Sent to {sentTo}.";
            return new RerunResult(OperatorOutcome.Done, repeated, new RerunResultDto(runId, documentId, sentTo, AlreadyRun: true, repeated));
        }

        try
        {
            var queueName = await SendAgainAsync(item, runId, actor, cancellationToken);
            await idempotency.CompleteAsync(claimKey, cancellationToken);
            LogRerun(logger, documentId, queueName, actor);
            var detail = $"Sent to {queueName}.";
            return new RerunResult(OperatorOutcome.Done, detail, new RerunResultDto(runId, documentId, queueName, AlreadyRun: false, detail));
        }
        catch
        {
            // Not finished: the same run id may be used again.
            await idempotency.ReleaseAsync(claimKey, CancellationToken.None);
            throw;
        }
    }

    private static string RerunMarker(Guid runId) => $"Rerun {runId:D} by ";

    private async Task<string> SendAgainAsync(LedgerItem item, Guid runId, string actor, CancellationToken cancellationToken)
    {
        await RemoveDeadLettersAsync(item.DocumentId, cancellationToken);

        var queue = item.ExtractionResultJson is null ? PipelineQueue.Ingest : PipelineQueue.Match;
        string body;
        if (queue == PipelineQueue.Ingest)
        {
            body = JsonSerializer.Serialize(
                new StorageEventNotification
                {
                    Records =
                    [
                        new StorageEventRecord
                        {
                            EventName = "ObjectCreated:Put",
                            S3 = new StorageEventEntity
                            {
                                Bucket = new StorageEventBucket { Name = item.Bucket },
                                Object = new StorageEventObject { Key = Uri.EscapeDataString(item.StorageKey) },
                            },
                        },
                    ],
                });
        }
        else
        {
            var content = await documents.ReadAsync(item.StorageKey, cancellationToken);
            body = JsonSerializer.Serialize(
                new DocumentExtractedMessage(
                    item.DocumentId, item.SubmissionId, item.Bucket, item.StorageKey, content.ETag, timeProvider.GetUtcNow()),
                JsonOptions);
        }

        await queues.SendAsync(queue, body, cancellationToken);
        await RecordAsync(
            item.DocumentId,
            item.SubmissionId,
            ProcessingStage.Rerun,
            StuckAfterFailure(item) ? WaitingStatus(queue) : null,
            $"{RerunMarker(runId)}{actor}: sent to {queues.NameOf(queue)}.",
            cancellationToken);

        return queues.NameOf(queue);
    }

    /// <summary>
    /// Sets a document aside: its file moves from incoming/ to quarantine/, its dead-letter
    /// messages are removed, and the ledger ends at QUARANTINED. Asking twice changes nothing more.
    /// </summary>
    public async Task<OperatorResult> QuarantineAsync(Guid documentId, string reason, string actor, CancellationToken cancellationToken)
    {
        var item = await ledger.GetAsync(documentId, cancellationToken);
        if (item is null)
        {
            return new OperatorResult(OperatorOutcome.NotFound, "The ledger has no such document.");
        }

        if (item.Status == LedgerStatus.Completed)
        {
            return new OperatorResult(OperatorOutcome.Conflict, "The document is completed. A completed document is not quarantined.");
        }

        await RemoveDeadLettersAsync(documentId, cancellationToken);
        if (item.Status == LedgerStatus.Quarantined)
        {
            return OperatorResult.Done("The document was already quarantined.");
        }

        var target = item.StorageKey.StartsWith(IncomingPrefix, StringComparison.Ordinal)
            ? string.Concat(QuarantinePrefix, item.StorageKey.AsSpan(IncomingPrefix.Length))
            : null;
        var moved = target is not null && await documents.MoveAsync(item.StorageKey, target, cancellationToken);

        await RecordAsync(
            item.DocumentId,
            item.SubmissionId,
            ProcessingStage.Quarantine,
            LedgerStatus.Quarantined,
            $"Quarantined by {actor}: {reason}" + (moved ? $" File moved to {target}." : " No file was moved."),
            cancellationToken);

        LogQuarantine(logger, documentId, actor, reason);
        return OperatorResult.Done(moved ? $"File moved to {target}." : "Ledger set to QUARANTINED; no file was moved.");
    }

    public async Task<LedgerDocumentDto?> GetDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        await ledger.GetAsync(documentId, cancellationToken) is { } item
            ? new LedgerDocumentDto(
                item.DocumentId,
                item.SubmissionId,
                item.Status.ToWire(),
                item.StorageKey,
                item.UpdatedAt,
                [.. item.Attempts.Select(a => new LedgerAttemptDto(a.At, a.Stage.ToString(), a.Outcome.ToString(), a.ReceiveCount, a.Error, a.Note))])
            : null;

    /// <summary>Deletes the document's messages from both dead-letter queues. Returns how many.</summary>
    public async Task<int> RemoveDeadLettersAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var queue in Enum.GetValues<PipelineQueue>())
        {
            foreach (var letter in await queues.ReceiveDeadLettersAsync(queue, LookVisibility, MaxMessages, cancellationToken))
            {
                if (Parse(queue, letter.Body)?.DocumentId == documentId)
                {
                    await queues.DeleteDeadLetterAsync(queue, letter.ReceiptHandle, cancellationToken);
                    removed++;
                }
                else
                {
                    await queues.ReleaseDeadLetterAsync(queue, letter.ReceiptHandle, cancellationToken);
                }
            }
        }

        return removed;
    }

    /// <summary>The document a queue message is about, or null for a message this system did not write.</summary>
    public static DocumentReference? Parse(PipelineQueue queue, string body)
    {
        try
        {
            if (queue == PipelineQueue.Match)
            {
                return JsonSerializer.Deserialize<DocumentExtractedMessage>(body, JsonOptions) is { } message
                       && message.DocumentId != Guid.Empty
                    ? new DocumentReference(message.DocumentId, message.SubmissionId, message.ObjectKey)
                    : null;
            }

            var encodedKey = JsonSerializer.Deserialize<StorageEventNotification>(body, JsonOptions)?.Records?
                .Select(record => record.S3?.Object?.Key)
                .FirstOrDefault(key => key is not null);
            if (encodedKey is null)
            {
                return null;
            }

            var objectKey = Uri.UnescapeDataString(encodedKey.Replace('+', ' '));
            return Document.TryParseStorageKey(objectKey, out var submissionId, out var documentId)
                ? new DocumentReference(documentId, submissionId, objectKey)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True when the pipeline gave up on the document: it needs attention and its last stage attempt failed.</summary>
    private static bool StuckAfterFailure(LedgerItem? item) =>
        item is { Status: LedgerStatus.NeedsAttention }
        && item.Attempts.LastOrDefault(a => a.Stage is ProcessingStage.Extract or ProcessingStage.Match) is { Outcome: AttemptOutcome.Failed };

    private static LedgerStatus WaitingStatus(PipelineQueue queue) =>
        queue == PipelineQueue.Ingest ? LedgerStatus.Received : LedgerStatus.Extracted;

    private Task RecordAsync(
        Guid documentId, Guid submissionId, ProcessingStage stage, LedgerStatus? newStatus, string note, CancellationToken cancellationToken) =>
        ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                NewStatus = newStatus,
                Attempt = new LedgerAttempt(timeProvider.GetUtcNow(), stage, AttemptOutcome.Succeeded, Note: note),
            },
            cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Redrive run {RunId} moved {Moved} message(s) out of {DeadLetterQueue}, requested by {Actor}")]
    private static partial void LogRedrive(ILogger logger, Guid runId, string deadLetterQueue, int moved, string actor);

    [LoggerMessage(Level = LogLevel.Information, Message = "Redrive run {RunId} for {DeadLetterQueue} was already used; nothing moved")]
    private static partial void LogRedriveRepeated(ILogger logger, Guid runId, string deadLetterQueue);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rerun {RunId} of document {DocumentId} was already used; nothing sent")]
    private static partial void LogRerunRepeated(ILogger logger, Guid runId, Guid documentId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} sent to {Queue} again, requested by {Actor}")]
    private static partial void LogRerun(ILogger logger, Guid documentId, string queue, string actor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Document {DocumentId} quarantined by {Actor}: {Reason}")]
    private static partial void LogQuarantine(ILogger logger, Guid documentId, string actor, string reason);
}

public sealed record DocumentReference(Guid DocumentId, Guid SubmissionId, string StorageKey);
