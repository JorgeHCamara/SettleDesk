using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;

namespace SettleDesk.FailureInjector;

/// <summary>
/// The six practice failures and the reset. Each one acts on the running system the way the
/// real failure would arrive: a file in the bucket, a flag the code reads, a paused consumer,
/// a message sent again.
/// </summary>
public sealed partial class LabService(
    ILabFlagStore flags,
    IConsumerControl consumers,
    IDocumentStore documents,
    ILedger ledger,
    IPipelineQueues queues,
    OperatorActions actions,
    TrafficState traffic,
    TimeProvider timeProvider,
    ILogger<LabService> logger)
{
    public const int MaxDocuments = 50;
    public const int DefaultDelaySeconds = 15;
    public const int DefaultSlowSqlMilliseconds = 2000;
    public const int DefaultDuplicates = 6;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan CompletionWait = TimeSpan.FromSeconds(90);

    public async Task<LabStateDto> GetStateAsync(CancellationToken cancellationToken)
    {
        var current = await flags.GetAsync(cancellationToken);
        IReadOnlyList<LabConsumerDto> consumerStates = [];
        string? consumerError = null;
#pragma warning disable CA1031 // The state page must load even when Lambda cannot be asked.
        try
        {
            consumerStates = [.. (await consumers.GetAsync(cancellationToken)).Select(c => new LabConsumerDto(queues.NameOf(c.Queue), c.Enabled, c.State))];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            consumerError = exception.Message;
        }
#pragma warning restore CA1031

        return new LabStateDto(
            new LabFlagsDto(current.ExtractDelaySeconds, current.SlowSqlMilliseconds, current.ApiFault),
            consumerStates,
            consumerError,
            traffic.Running,
            traffic.Requests,
            traffic.LastError,
            current.AnyOn || consumerStates.Any(c => !c.Enabled));
    }

    /// <summary>Failure 1, and the dead-letter fill: files that cannot be read as PDF arrive in the bucket.</summary>
    public async Task<LabActionDto> PoisonAsync(int count, CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < Math.Clamp(count, 1, MaxDocuments); i++)
        {
            var bytes = Encoding.ASCII.GetBytes(
                $"%PDF-1.7\n% Practice failure: this file is not a readable PDF. {Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}\n");
            ids.Add((await PutDocumentAsync(bytes, "Lab: poison document placed in the bucket.", cancellationToken)).DocumentId);
        }

        LogFailure(logger, "poison", $"{ids.Count} unreadable document(s) uploaded");
        return new LabActionDto(
            "poison",
            $"{ids.Count} unreadable document(s) uploaded. Each fails extraction three times and then sits in {queues.DeadLetterNameOf(PipelineQueue.Ingest)}.",
            ids);
    }

    /// <summary>Failure 2: the extract stage waits longer than the function is allowed to run.</summary>
    public async Task<LabActionDto> TimeoutAsync(bool enabled, int seconds, int documentCount, CancellationToken cancellationToken)
    {
        var current = await flags.GetAsync(cancellationToken);
        await flags.SetAsync(current with { ExtractDelaySeconds = enabled ? Math.Clamp(seconds, 1, 120) : 0 }, cancellationToken);

        var ids = new List<Guid>();
        if (enabled)
        {
            // The workers read the flag at most two seconds late; the documents follow after that.
            await Task.Delay(CachedLabFlags.MaxAge + TimeSpan.FromSeconds(1), timeProvider, cancellationToken);
            ids.AddRange(await PutValidDocumentsAsync(documentCount, "Lab: document for the timeout practice.", cancellationToken));
        }

        LogFailure(logger, "timeout", enabled ? $"extract delay {seconds} s, {ids.Count} document(s) uploaded" : "off");
        return new LabActionDto(
            "timeout",
            enabled
                ? $"The extract stage now waits {seconds} s per document. {ids.Count} document(s) uploaded to run into it."
                : "The extract delay is off.",
            ids);
    }

    /// <summary>Failure 3: every settlement read waits inside SQL Server. Synthetic requests make it visible.</summary>
    public async Task<LabActionDto> SlowSqlAsync(bool enabled, int milliseconds, CancellationToken cancellationToken)
    {
        var current = await flags.GetAsync(cancellationToken);
        await flags.SetAsync(current with { SlowSqlMilliseconds = enabled ? Math.Clamp(milliseconds, 1, 30_000) : 0 }, cancellationToken);
        LogFailure(logger, "slow-sql", enabled ? $"{milliseconds} ms per settlement read" : "off");
        return new LabActionDto(
            "slow-sql",
            enabled
                ? $"Settlement reads now wait {milliseconds} ms in SQL Server. Synthetic requests to GET /api/invoices run while this is on."
                : "The SQL delay is off.",
            []);
    }

    /// <summary>Failure 4: Lambda stops polling ingest-queue while documents keep arriving.</summary>
    public async Task<LabActionDto> BacklogAsync(bool enabled, int documentCount, CancellationToken cancellationToken)
    {
        await consumers.SetEnabledAsync(PipelineQueue.Ingest, !enabled, cancellationToken);
        var ids = enabled
            ? await PutValidDocumentsAsync(documentCount, "Lab: document for the backlog practice.", cancellationToken)
            : [];

        LogFailure(logger, "backlog", enabled ? $"consumer of ingest-queue paused, {ids.Count} document(s) uploaded" : "consumer resumed");
        return new LabActionDto(
            "backlog",
            enabled
                ? $"The consumer of {queues.NameOf(PipelineQueue.Ingest)} is paused and {ids.Count} document(s) are waiting behind it."
                : $"The consumer of {queues.NameOf(PipelineQueue.Ingest)} is running again.",
            ids);
    }

    /// <summary>Failure 5: a document is processed, and then its match message is delivered again and again.</summary>
    public async Task<LabActionDto?> DuplicateAsync(int count, CancellationToken cancellationToken)
    {
        var stored = await PutDocumentAsync(ValidDocument(), "Lab: document for the duplicate-delivery practice.", cancellationToken);

        var deadline = timeProvider.GetUtcNow() + CompletionWait;
        while ((await ledger.GetAsync(stored.DocumentId, cancellationToken))?.Status != LedgerStatus.Completed)
        {
            if (timeProvider.GetUtcNow() >= deadline)
            {
                return null;
            }

            await Task.Delay(TimeSpan.FromSeconds(2), timeProvider, cancellationToken);
        }

        var body = JsonSerializer.Serialize(
            new DocumentExtractedMessage(
                stored.DocumentId, stored.SubmissionId, documents.Bucket, stored.StorageKey, stored.ETag, timeProvider.GetUtcNow()),
            JsonOptions);
        var sent = Math.Clamp(count, 1, MaxDocuments);
        for (var i = 0; i < sent; i++)
        {
            await queues.SendAsync(PipelineQueue.Match, body, cancellationToken);
        }

        LogFailure(logger, "duplicate", $"match message of {stored.DocumentId} sent {sent} more time(s)");
        return new LabActionDto(
            "duplicate",
            $"Document {stored.DocumentId} completed, then its match message was sent {sent} more time(s). Each one must be dropped.",
            [stored.DocumentId]);
    }

    /// <summary>Failure 6: the API throws on every business route. Synthetic requests make it visible.</summary>
    public async Task<LabActionDto> BadDeployAsync(bool enabled, CancellationToken cancellationToken)
    {
        var current = await flags.GetAsync(cancellationToken);
        await flags.SetAsync(current with { ApiFault = enabled }, cancellationToken);
        LogFailure(logger, "bad-deploy", enabled ? "on" : "off");
        return new LabActionDto(
            "bad-deploy",
            enabled
                ? "The API now answers 500 on its business routes. Synthetic requests to GET /api/invoices run while this is on."
                : "The API fault is off.",
            []);
    }

    /// <summary>
    /// Back to normal: flags off, consumers running, dead-letter queues empty. Documents that
    /// were dead-lettered are quarantined, so the ledger says what happened to them.
    /// </summary>
    public async Task<LabActionDto> ResetAsync(CancellationToken cancellationToken)
    {
        await flags.SetAsync(LabFlags.Off, cancellationToken);

        var notes = new List<string> { "Flags off." };
#pragma warning disable CA1031 // The rest of the reset still runs when Lambda cannot be asked.
        try
        {
            foreach (var queue in Enum.GetValues<PipelineQueue>())
            {
                await consumers.SetEnabledAsync(queue, true, cancellationToken);
            }

            notes.Add("Consumers running.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            notes.Add($"Consumers not changed: {exception.Message}");
        }
#pragma warning restore CA1031

        var quarantined = new List<Guid>();
        var deleted = 0;
        foreach (var queue in Enum.GetValues<PipelineQueue>())
        {
            foreach (var letter in await actions.BrowseAsync(queue, cancellationToken))
            {
                if (letter.DocumentId is not { } documentId || quarantined.Contains(documentId))
                {
                    continue;
                }

                var result = await actions.QuarantineAsync(documentId, "Lab reset.", "lab", cancellationToken);
                if (result.Outcome == OperatorOutcome.Done)
                {
                    quarantined.Add(documentId);
                }
                else
                {
                    deleted += await actions.RemoveDeadLettersAsync(documentId, cancellationToken);
                }
            }

            // What is left belongs to no document this system knows.
            foreach (var letter in await queues.ReceiveDeadLettersAsync(queue, TimeSpan.FromSeconds(30), 500, cancellationToken))
            {
                await queues.DeleteDeadLetterAsync(queue, letter.ReceiptHandle, cancellationToken);
                deleted++;
            }
        }

        notes.Add($"{quarantined.Count} dead-lettered document(s) quarantined, {deleted} other message(s) deleted.");
        LogFailure(logger, "reset", string.Join(" ", notes));
        return new LabActionDto("reset", string.Join(" ", notes), quarantined);
    }

    private async Task<List<Guid>> PutValidDocumentsAsync(int count, string note, CancellationToken cancellationToken)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < Math.Clamp(count, 0, MaxDocuments); i++)
        {
            ids.Add((await PutDocumentAsync(ValidDocument(), note, cancellationToken)).DocumentId);
        }

        return ids;
    }

    /// <summary>Writes the ledger item first and the file second, as the API does for an upload.</summary>
    private async Task<(Guid DocumentId, Guid SubmissionId, string StorageKey, string ETag)> PutDocumentAsync(
        byte[] bytes, string note, CancellationToken cancellationToken)
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var storageKey = Document.BuildStorageKey(submissionId, documentId);
        var now = timeProvider.GetUtcNow();

        await ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.Received,
                Bucket = documents.Bucket,
                StorageKey = storageKey,
                UpdatedAt = now,
                Attempts = [new LedgerAttempt(now, ProcessingStage.Upload, AttemptOutcome.Succeeded, Note: note)],
            },
            cancellationToken);

        using var content = new MemoryStream(bytes);
        var stored = await documents.SaveAsync(storageKey, content, "application/pdf", cancellationToken);
        return (documentId, submissionId, storageKey, stored.ETag);
    }

    private static byte[] ValidDocument()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("packing-list.pdf")
            ?? throw new InvalidOperationException("The embedded sample document is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Practice failure {Failure}: {Detail}")]
    private static partial void LogFailure(ILogger logger, string failure, string detail);
}
