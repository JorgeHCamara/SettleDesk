using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class ExtractDocumentHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid SubmissionId = Guid.Parse("5b3f1c2e-0000-4000-8000-000000000001");
    private static readonly Guid DocumentId = Guid.Parse("d0c5e7a1-0000-4000-8000-000000000001");

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly InMemoryIdempotencyStore _idempotency = new();
    private readonly RecordingExtractionPublisher _publisher = new();
    private readonly RecordingMetrics _metrics = new();
    private readonly SwitchableLabFlags _lab = new();
    private readonly FixedTimeProvider _time = new(Now);
    private readonly string _key = Document.BuildStorageKey(SubmissionId, DocumentId);
    private readonly ExtractDocumentHandler _handler;

    public ExtractDocumentHandlerTests()
    {
        // The "PDF reader" of these tests hands back the bytes as text; unreadable bytes throw.
        var reader = Substitute.For<IPdfTextReader>();
        reader.ReadText(Arg.Any<ReadOnlyMemory<byte>>()).Returns(call =>
        {
            var text = Encoding.UTF8.GetString(call.Arg<ReadOnlyMemory<byte>>().Span);
            return text.StartsWith("corrupt", StringComparison.Ordinal)
                ? throw new DocumentUnreadableException(text.Length > 100 ? text : "The file is not a readable PDF.")
                : text;
        });

        _handler = new ExtractDocumentHandler(
            _store,
            new DeterministicDocumentExtractor(reader, new ExtractedDocumentValidator()),
            _ledger,
            _idempotency,
            _publisher,
            _metrics,
            _lab,
            new PipelineOptions(),
            _time,
            NullLogger<ExtractDocumentHandler>.Instance);
    }

    private ExtractDocumentCommand Delivery(int receiveCount) => new(_store.Bucket, _key, "etag-1", receiveCount);

    private async Task SeedReceivedAsync(string content)
    {
        _store.Put(_key, Encoding.UTF8.GetBytes(content));
        await _ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = DocumentId,
                SubmissionId = SubmissionId,
                Status = LedgerStatus.Received,
                Bucket = _store.Bucket,
                StorageKey = _key,
                UpdatedAt = Now,
            },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_readable_document_ends_EXTRACTED_with_its_fields_and_goes_to_matching()
    {
        await SeedReceivedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        var item = _ledger.Single(DocumentId);
        item.Status.Should().Be(LedgerStatus.Extracted);
        item.ExtractionResultJson.Should().Contain("\"documentReference\":\"INV-8841\"")
            .And.Contain("\"totalAmount\":288000.00").And.Contain("\"currency\":\"CAD\"").And.Contain("\"quantity\":400");
        item.IdempotencyKey.Should().Be(IdempotencyKey.Compute(_store.Bucket, _key, "etag-1", ProcessingStage.Extract));
        item.Attempts.Should().ContainSingle().Which.Should().Be(
            new LedgerAttempt(Now, ProcessingStage.Extract, AttemptOutcome.Succeeded, 1));

        _publisher.Messages.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            DocumentId,
            SubmissionId,
            Bucket = _store.Bucket,
            ObjectKey = _key,
            ExtractedAt = Now,
        });
    }

    [Fact]
    public async Task The_same_delivery_twice_extracts_and_publishes_once_and_counts_one_rejection()
    {
        using var rejections = new RejectionCounter();
        await SeedReceivedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        var before = _ledger.Single(DocumentId);
        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _publisher.Messages.Should().ContainSingle("a second message to match-queue could become a second invoice");
        _ledger.Single(DocumentId).Should().BeSameAs(before, "a duplicate delivery writes nothing");
        rejections.Count(ProcessingStage.Extract).Should().Be(1);
    }

    [Fact]
    public async Task Each_delivery_is_counted_once_with_its_outcome_and_duration()
    {
        await SeedReceivedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _metrics.Total(PipelineMetricNames.DocumentsProcessed, "Extract").Should().Be(1, "the duplicate did no work");
        _metrics.Total(PipelineMetricNames.DocumentsFailed, "Extract").Should().Be(0);
        _metrics.Total(PipelineMetricNames.IdempotencyRejections, "Extract").Should().Be(1);
        _metrics.Outcomes("Extract").Should().Equal("succeeded", "duplicate");
        _metrics.Durations.Should().OnlyContain(d => d.Name == PipelineMetricNames.StageDuration && d.Seconds >= 0);
    }

    [Fact]
    public async Task A_failed_delivery_is_counted_as_failed()
    {
        await SeedReceivedAsync("corrupt");

        await FluentActions.Awaiting(() => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken))
            .Should().ThrowAsync<Exception>();

        _metrics.Total(PipelineMetricNames.DocumentsFailed, "Extract").Should().Be(1);
        _metrics.Total(PipelineMetricNames.DocumentsProcessed, "Extract").Should().Be(0);
        _metrics.Outcomes("Extract").Should().Equal("failed");
    }

    [Fact]
    public async Task The_extraction_message_carries_the_trace_of_the_delivery()
    {
        await SeedReceivedAsync(SampleText.CommercialInvoice);
        using var activity = new System.Diagnostics.Activity("extract").Start();

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        _publisher.Messages.Should().ContainSingle().Which.TraceParent.Should().Be(activity.Id);
    }

    [Fact]
    public async Task A_delivery_that_overlaps_one_in_progress_goes_back_to_the_queue_untouched()
    {
        await SeedReceivedAsync(SampleText.CommercialInvoice);
        var before = _ledger.Single(DocumentId);
        _idempotency.Hold(IdempotencyKey.Compute(_store.Bucket, _key, "etag-1", ProcessingStage.Extract));

        var deliver = () => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<WorkInProgressException>();
        _ledger.Single(DocumentId).Should().BeSameAs(before);
        _publisher.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_attempt_gives_the_claim_back_so_the_next_delivery_can_succeed()
    {
        await SeedReceivedAsync(SampleText.PackingList);
        _publisher.FailPublishes = true;
        var failing = () => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        await failing.Should().ThrowAsync<InvalidOperationException>();
        _idempotency.HeldKeys.Should().BeEmpty();

        _publisher.FailPublishes = false;
        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.Extracted);
        _publisher.Messages.Should().ContainSingle();
    }

    [Fact]
    public async Task A_corrupt_document_fails_three_deliveries_and_ends_NEEDS_ATTENTION_with_the_trail()
    {
        await SeedReceivedAsync("corrupt bytes");

        for (var receiveCount = 1; receiveCount <= 3; receiveCount++)
        {
            var deliver = () => _handler.HandleAsync(Delivery(receiveCount), TestContext.Current.CancellationToken);
            await deliver.Should().ThrowAsync<DocumentUnreadableException>("the queue must redeliver the message");

            var expected = receiveCount < 3 ? LedgerStatus.Extracting : LedgerStatus.NeedsAttention;
            _ledger.Single(DocumentId).Status.Should().Be(expected, $"delivery {receiveCount} of 3");
            _time.Advance(TimeSpan.FromSeconds(30));
        }

        var item = _ledger.Single(DocumentId);
        item.Attempts.Should().HaveCount(3);
        item.Attempts.Select(a => a.ReceiveCount).Should().Equal(1, 2, 3);
        item.Attempts.Should().OnlyContain(a =>
            a.Stage == ProcessingStage.Extract
            && a.Outcome == AttemptOutcome.Failed
            && a.Error == "DocumentUnreadableException: The file is not a readable PDF.");
        item.Attempts.Select(a => a.At).Should().BeInAscendingOrder();
        item.ExtractionResultJson.Should().BeNull();
        _publisher.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_object_is_a_failed_attempt()
    {
        var deliver = () => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<KeyNotFoundException>();
        var item = _ledger.Single(DocumentId);
        item.SubmissionId.Should().Be(SubmissionId, "the worker creates the item when the upload's own write was lost");
        item.Status.Should().Be(LedgerStatus.Received, "the object is read before the claim, and EXTRACTING is written after it");
        item.Attempts.Should().ContainSingle().Which.Outcome.Should().Be(AttemptOutcome.Failed);
    }

    [Fact]
    public async Task A_publish_failure_is_recorded_and_thrown_so_the_message_is_redelivered()
    {
        await SeedReceivedAsync(SampleText.PackingList);
        _publisher.FailPublishes = true;

        var deliver = () => _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<InvalidOperationException>();
        _ledger.Single(DocumentId).Attempts.Should().HaveCount(2);
        _ledger.Single(DocumentId).Attempts[^1].Should().Match<LedgerAttempt>(a =>
            a.Outcome == AttemptOutcome.Failed && a.ReceiveCount == 2 && a.Error!.StartsWith("InvalidOperationException"));
    }

    [Fact]
    public async Task A_long_error_is_cut_to_the_ledger_limit()
    {
        _store.Put(_key, Encoding.UTF8.GetBytes("corrupt " + new string('x', 2000)));

        var deliver = () => _handler.HandleAsync(Delivery(3), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<DocumentUnreadableException>();
        _ledger.Single(DocumentId).Attempts.Should().ContainSingle()
            .Which.Error.Should().HaveLength(ExtractDocumentHandler.ErrorMaxLength);
    }

    [Theory]
    [InlineData("quarantine/2e0f6f0a-7f5c-4d5a-9a53-0c8f3f1c2e01/file.pdf")]
    [InlineData("incoming/not-a-guid/also-not.pdf")]
    [InlineData("incoming/readme.txt")]
    public async Task A_key_the_API_did_not_create_is_dropped_without_touching_the_ledger(string key)
    {
        await _handler.HandleAsync(new ExtractDocumentCommand("bucket", key, "etag", 1), TestContext.Current.CancellationToken);

        (await _ledger.GetManyAsync([DocumentId], TestContext.Current.CancellationToken)).Should().BeEmpty();
        _publisher.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancellation_at_the_function_deadline_is_recorded_as_a_failed_attempt()
    {
        await SeedReceivedAsync(SampleText.BillOfLading);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var deliver = () => _handler.HandleAsync(Delivery(1), cancelled.Token);

        await deliver.Should().ThrowAsync<OperationCanceledException>();
        // A timeout uses up a delivery like any other failure, so the ledger and the error rate must show it.
        _ledger.Single(DocumentId).Attempts.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Stage = ProcessingStage.Extract,
            Outcome = AttemptOutcome.Failed,
            ReceiveCount = 1,
            Error = "Timeout: the stage did not finish before the function's deadline.",
        });
        _idempotency.HeldKeys.Should().BeEmpty();
    }
}
