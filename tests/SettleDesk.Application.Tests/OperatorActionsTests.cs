using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class OperatorActionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly InMemoryPipelineQueues _queues = new();
    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryIdempotencyStore _idempotency = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly OperatorActions _actions;

    public OperatorActionsTests() =>
        _actions = new OperatorActions(
            _queues, _ledger, _idempotency, _store, new FixedTimeProvider(Now), NullLogger<OperatorActions>.Instance);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A document that failed extraction three times: NEEDS_ATTENTION, its S3 notification in ingest-dlq.</summary>
    private async Task<(Guid DocumentId, string Key)> DeadLetteredAtExtractAsync()
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        _store.Put(key, Encoding.UTF8.GetBytes("corrupt"));
        await _ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.NeedsAttention,
                Bucket = _store.Bucket,
                StorageKey = key,
                UpdatedAt = Now,
                Attempts = [new LedgerAttempt(Now, ProcessingStage.Extract, AttemptOutcome.Failed, 3, "The file is not a readable PDF.")],
            },
            Ct);
        _queues.AddDeadLetter(PipelineQueue.Ingest, IngestBody(key));
        return (documentId, key);
    }

    /// <summary>A document that was extracted and then failed matching: its match message is in match-dlq.</summary>
    private async Task<Guid> DeadLetteredAtMatchAsync()
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        _store.Put(key, Encoding.UTF8.GetBytes("invoice"));
        await _ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.NeedsAttention,
                Bucket = _store.Bucket,
                StorageKey = key,
                UpdatedAt = Now,
                ExtractionResultJson = "{}",
                Attempts =
                [
                    new LedgerAttempt(Now, ProcessingStage.Extract, AttemptOutcome.Succeeded, 1),
                    new LedgerAttempt(Now, ProcessingStage.Match, AttemptOutcome.Failed, 3, "Timeout"),
                ],
            },
            Ct);
        _queues.AddDeadLetter(
            PipelineQueue.Match,
            JsonSerializer.Serialize(new DocumentExtractedMessage(documentId, submissionId, _store.Bucket, key, "etag-1", Now), Web));
        return documentId;
    }

    private string IngestBody(string key) => JsonSerializer.Serialize(new StorageEventNotification
    {
        Records =
        [
            new StorageEventRecord
            {
                EventName = "ObjectCreated:Put",
                S3 = new StorageEventEntity
                {
                    Bucket = new StorageEventBucket { Name = _store.Bucket },
                    Object = new StorageEventObject { Key = Uri.EscapeDataString(key) },
                },
            },
        ],
    });

    [Fact]
    public async Task Browsing_shows_each_dead_letter_with_its_ledger_state_and_leaves_it_in_place()
    {
        var (documentId, key) = await DeadLetteredAtExtractAsync();
        _queues.AddDeadLetter(PipelineQueue.Ingest, "not json at all");

        var letters = await _actions.BrowseAsync(PipelineQueue.Ingest, Ct);

        letters.Should().HaveCount(2);
        letters.Should().ContainSingle(l => l.DocumentId == documentId).Which.Should().BeEquivalentTo(new
        {
            Queue = "ingest-dlq",
            StorageKey = key,
            LedgerStatus = "NEEDS_ATTENTION",
            LastError = "The file is not a readable PDF.",
        });
        letters.Should().ContainSingle(l => l.DocumentId == null, "a message nobody can parse is still listed");
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(2);
        _queues.HiddenCount.Should().Be(0, "looking gives every message back at once");
    }

    [Fact]
    public async Task Redrive_moves_every_message_back_and_writes_the_attempt_to_the_ledger()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        var runId = Guid.CreateVersion7();

        var result = await _actions.RedriveAsync(PipelineQueue.Ingest, runId, "Ana", Ct);

        result.Should().BeEquivalentTo(new { RunId = runId, Queue = "ingest-dlq", Moved = 1, AlreadyRun = false });
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(0);
        _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle();
        var item = _ledger.Single(documentId);
        item.Status.Should().Be(LedgerStatus.Received, "the document waits for extraction again");
        item.Attempts[^1].Should().BeEquivalentTo(new
        {
            Stage = ProcessingStage.Redrive,
            Outcome = AttemptOutcome.Succeeded,
            Note = $"Redrive run {runId:D} by Ana: ingest-dlq to ingest-queue.",
        });
    }

    [Fact]
    public async Task The_same_redrive_run_a_second_time_moves_nothing()
    {
        var documentId = await DeadLetteredAtMatchAsync();
        var runId = Guid.CreateVersion7();
        await _actions.RedriveAsync(PipelineQueue.Match, runId, "Ana", Ct);

        // A message that arrives after the first click must not be swept up by the repeat.
        var later = await DeadLetteredAtMatchAsync();
        var second = await _actions.RedriveAsync(PipelineQueue.Match, runId, "Ana", Ct);

        second.Should().BeEquivalentTo(new { Moved = 0, AlreadyRun = true });
        _queues.Sent[PipelineQueue.Match].Should().ContainSingle();
        _queues.DeadLetterCount(PipelineQueue.Match).Should().Be(1);
        _ledger.Single(documentId).Status.Should().Be(LedgerStatus.Extracted);
        _ledger.Single(documentId).Attempts.Count(a => a.Stage == ProcessingStage.Redrive).Should().Be(1);
        _ledger.Single(later).Attempts.Should().NotContain(a => a.Stage == ProcessingStage.Redrive);
    }

    [Fact]
    public async Task A_redrive_that_fails_half_way_can_be_finished_with_the_same_run_id()
    {
        await DeadLetteredAtExtractAsync();
        await DeadLetteredAtExtractAsync();
        var runId = Guid.CreateVersion7();
        _queues.FailOnSend = 2;

        var failing = () => _actions.RedriveAsync(PipelineQueue.Ingest, runId, "Ana", Ct);
        await failing.Should().ThrowAsync<InvalidOperationException>();
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(1);

        _queues.ExpireVisibility();
        var retry = await _actions.RedriveAsync(PipelineQueue.Ingest, runId, "Ana", Ct);

        retry.Should().BeEquivalentTo(new { Moved = 1, AlreadyRun = false });
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(0);
        _queues.Sent[PipelineQueue.Ingest].Should().HaveCount(2);
    }

    [Fact]
    public async Task Redrive_does_not_touch_the_status_of_a_document_that_is_not_stuck()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        await _ledger.RecordAttemptAsync(
            new LedgerUpdate { DocumentId = documentId, SubmissionId = Guid.Empty, NewStatus = LedgerStatus.Quarantined }, Ct);

        await _actions.RedriveAsync(PipelineQueue.Ingest, Guid.CreateVersion7(), "Ana", Ct);

        _ledger.Single(documentId).Status.Should().Be(LedgerStatus.Quarantined);
    }

    [Fact]
    public async Task Quarantine_moves_the_file_removes_the_dead_letter_and_ends_the_ledger()
    {
        var (documentId, key) = await DeadLetteredAtExtractAsync();
        var other = await DeadLetteredAtExtractAsync();

        var result = await _actions.QuarantineAsync(documentId, "Corrupt PDF, INC-017.", "Ana", Ct);

        result.Outcome.Should().Be(OperatorOutcome.Done);
        var quarantineKey = "quarantine/" + key["incoming/".Length..];
        _store.Keys.Should().Contain(quarantineKey).And.NotContain(key);
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(1, "only this document's message is removed");
        _queues.HiddenCount.Should().Be(0);
        var item = _ledger.Single(documentId);
        item.Status.Should().Be(LedgerStatus.Quarantined);
        item.Attempts[^1].Stage.Should().Be(ProcessingStage.Quarantine);
        item.Attempts[^1].Note.Should().Be($"Quarantined by Ana: Corrupt PDF, INC-017. File moved to {quarantineKey}.");
        _ledger.Single(other.DocumentId).Status.Should().Be(LedgerStatus.NeedsAttention);

        var again = await _actions.QuarantineAsync(documentId, "Corrupt PDF, INC-017.", "Ana", Ct);
        again.Outcome.Should().Be(OperatorOutcome.Done);
        _ledger.Single(documentId).Attempts.Count(a => a.Stage == ProcessingStage.Quarantine).Should().Be(1, "asking twice records once");
    }

    [Fact]
    public async Task A_completed_or_unknown_document_is_not_quarantined()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        await _ledger.RecordAttemptAsync(
            new LedgerUpdate { DocumentId = documentId, SubmissionId = Guid.Empty, NewStatus = LedgerStatus.Completed }, Ct);

        (await _actions.QuarantineAsync(documentId, "reason", "Ana", Ct)).Outcome.Should().Be(OperatorOutcome.Conflict);
        (await _actions.QuarantineAsync(Guid.CreateVersion7(), "reason", "Ana", Ct)).Outcome.Should().Be(OperatorOutcome.NotFound);
    }

    [Fact]
    public async Task Rerun_sends_a_document_without_fields_to_extraction_and_takes_it_out_of_the_dead_letter_queue()
    {
        var (documentId, key) = await DeadLetteredAtExtractAsync();

        var runId = Guid.CreateVersion7();

        var result = await _actions.RerunAsync(documentId, runId, "Ana", Ct);

        result.Outcome.Should().Be(OperatorOutcome.Done);
        result.Rerun.Should().BeEquivalentTo(new { RunId = runId, DocumentId = documentId, Queue = "ingest-queue", AlreadyRun = false });
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(0);
        OperatorActions.Parse(PipelineQueue.Ingest, _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle().Subject)
            .Should().BeEquivalentTo(new { DocumentId = documentId, StorageKey = key });
        _ledger.Single(documentId).Status.Should().Be(LedgerStatus.Received);
        _ledger.Single(documentId).Attempts[^1].Should().BeEquivalentTo(new
        {
            Stage = ProcessingStage.Rerun,
            Note = $"Rerun {runId:D} by Ana: sent to ingest-queue.",
        });
    }

    [Fact]
    public async Task Rerun_asked_twice_with_the_same_run_id_sends_one_message_and_writes_one_attempt()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        var runId = Guid.CreateVersion7();

        var first = await _actions.RerunAsync(documentId, runId, "Ana", Ct);
        var second = await _actions.RerunAsync(documentId, runId, "Ana", Ct);

        first.Rerun!.AlreadyRun.Should().BeFalse();
        second.Outcome.Should().Be(OperatorOutcome.Done);
        second.Rerun.Should().BeEquivalentTo(
            new { RunId = runId, DocumentId = documentId, Queue = "ingest-queue", AlreadyRun = true, Detail = "Sent to ingest-queue." },
            "a repeat answers with what the first run did");
        _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle();
        _ledger.Single(documentId).Attempts.Should().ContainSingle(a => a.Stage == ProcessingStage.Rerun);
    }

    [Fact]
    public async Task A_new_run_id_reruns_the_document_again()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();

        await _actions.RerunAsync(documentId, Guid.CreateVersion7(), "Ana", Ct);
        var again = await _actions.RerunAsync(documentId, Guid.CreateVersion7(), "Ana", Ct);

        again.Rerun!.AlreadyRun.Should().BeFalse("a different run id is a different decision by the operator");
        _queues.Sent[PipelineQueue.Ingest].Should().HaveCount(2);
        _ledger.Single(documentId).Attempts.Count(a => a.Stage == ProcessingStage.Rerun).Should().Be(2);
    }

    [Fact]
    public async Task A_rerun_that_fails_gives_its_run_id_back()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        var runId = Guid.CreateVersion7();
        _queues.FailOnSend = 1;

        var failing = () => _actions.RerunAsync(documentId, runId, "Ana", Ct);
        await failing.Should().ThrowAsync<InvalidOperationException>();
        _queues.FailOnSend = null;

        var retry = await _actions.RerunAsync(documentId, runId, "Ana", Ct);

        retry.Rerun!.AlreadyRun.Should().BeFalse("the first try sent nothing, so the same run id still works");
        _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle();
        _ledger.Single(documentId).Attempts.Should().ContainSingle(a => a.Stage == ProcessingStage.Rerun);
    }

    [Fact]
    public async Task Rerun_sends_an_extracted_document_straight_to_matching()
    {
        var documentId = await DeadLetteredAtMatchAsync();

        await _actions.RerunAsync(documentId, Guid.CreateVersion7(), "Ana", Ct);

        _queues.Sent[PipelineQueue.Ingest].Should().BeEmpty();
        OperatorActions.Parse(PipelineQueue.Match, _queues.Sent[PipelineQueue.Match].Should().ContainSingle().Subject)!
            .DocumentId.Should().Be(documentId);
        _queues.DeadLetterCount(PipelineQueue.Match).Should().Be(0);
        _ledger.Single(documentId).Status.Should().Be(LedgerStatus.Extracted);
    }

    [Fact]
    public async Task A_quarantined_document_is_not_rerun()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        await _actions.QuarantineAsync(documentId, "reason", "Ana", Ct);

        (await _actions.RerunAsync(documentId, Guid.CreateVersion7(), "Ana", Ct)).Outcome.Should().Be(OperatorOutcome.Conflict);
        _queues.Sent[PipelineQueue.Ingest].Should().BeEmpty();
    }

    [Fact]
    public async Task The_document_view_lists_every_attempt_with_its_note()
    {
        var (documentId, _) = await DeadLetteredAtExtractAsync();
        await _actions.RedriveAsync(PipelineQueue.Ingest, Guid.CreateVersion7(), "Ana", Ct);

        var view = await _actions.GetDocumentAsync(documentId, Ct);

        view!.Status.Should().Be("RECEIVED");
        view.Attempts.Select(a => a.Stage).Should().Equal("Extract", "Redrive");
        view.Attempts[1].Note.Should().StartWith("Redrive run ");
        (await _actions.GetDocumentAsync(Guid.CreateVersion7(), Ct)).Should().BeNull();
    }
}
