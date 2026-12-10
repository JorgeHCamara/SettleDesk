using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class LabTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Flags_are_read_once_and_reused_for_two_seconds()
    {
        var store = Substitute.For<ILabFlagStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns(new LabFlags { ApiFault = true });
        var time = new FixedTimeProvider(Now);
        var flags = new CachedLabFlags(store, time);
        var ct = TestContext.Current.CancellationToken;

        (await flags.CurrentAsync(ct)).ApiFault.Should().BeTrue();
        await flags.CurrentAsync(ct);
        await store.Received(1).GetAsync(Arg.Any<CancellationToken>());

        time.Advance(CachedLabFlags.MaxAge + TimeSpan.FromMilliseconds(1));
        await flags.CurrentAsync(ct);
        await store.Received(2).GetAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_flag_store_that_cannot_be_read_means_no_practice_failure()
    {
        var store = Substitute.For<ILabFlagStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("DynamoDB is away"));
        var flags = new CachedLabFlags(store, new FixedTimeProvider(Now));

        (await flags.CurrentAsync(TestContext.Current.CancellationToken)).Should().Be(LabFlags.Off);
    }

    [Fact]
    public async Task An_extraction_cut_off_by_the_function_deadline_is_recorded_as_a_failed_attempt()
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        var ledger = new InMemoryLedger();
        var store = new InMemoryDocumentStore();
        var idempotency = new InMemoryIdempotencyStore();
        var metrics = new RecordingMetrics();
        var ct = TestContext.Current.CancellationToken;
        store.Put(key, "invoice"u8.ToArray());
        await ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.Received,
                Bucket = store.Bucket,
                StorageKey = key,
                UpdatedAt = Now,
            },
            ct);

        // The practice delay is longer than the time the function has: the worker cancels first.
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var handler = new ExtractDocumentHandler(
            store,
            Substitute.For<IDocumentExtractor>(),
            ledger,
            idempotency,
            new RecordingExtractionPublisher(),
            metrics,
            new SwitchableLabFlags { Flags = new LabFlags { ExtractDelaySeconds = 30 } },
            new PipelineOptions(),
            TimeProvider.System,
            NullLogger<ExtractDocumentHandler>.Instance);

        var run = () => handler.HandleAsync(new ExtractDocumentCommand(store.Bucket, key, "etag-1", 1), deadline.Token);

        await run.Should().ThrowAsync<OperationCanceledException>();
        var attempt = ledger.Single(documentId).Attempts[^1];
        attempt.Outcome.Should().Be(AttemptOutcome.Failed);
        attempt.Error.Should().StartWith("Timeout:");
        idempotency.HeldKeys.Should().BeEmpty("the claim is given back so the next delivery can try again");
    }
}
