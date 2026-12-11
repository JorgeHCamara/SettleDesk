using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Settlement;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public sealed class MatchDocumentHandlerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid SubmissionId = Guid.Parse("5b000000-0000-4000-8000-000000000001");
    private static readonly Guid DocumentId = Guid.Parse("d0c00000-0000-4000-8000-000000000001");
    private static readonly Guid WascanaId = Guid.NewGuid();

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryIdempotencyStore _idempotency = new();
    private readonly InMemorySettlementRepository _settlement = new();
    private readonly RejectionCounter _rejections = new();
    private readonly RecordingMetrics _metrics = new();
    private readonly FixedTimeProvider _time = new(Now);
    private readonly Contract _contract = new(
        Guid.NewGuid(), "CTR-1042", "Canola", 400m, "tonne", 720.00m, "CAD", "CPT", WascanaId, Guid.NewGuid(), new DateOnly(2026, 9, 14));

    private readonly Delivery _delivery;
    private readonly MatchDocumentHandler _handler;

    public MatchDocumentHandlerTests()
    {
        _delivery = new Delivery(Guid.NewGuid(), _contract.Id, 400m, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, 18));
        _settlement.Contracts.Add(new ContractCandidate(_contract, "Wascana Plains Grain Co-operative"));
        _settlement.Deliveries.Add(_delivery);
        _handler = new MatchDocumentHandler(
            _ledger, _idempotency, _settlement, _metrics, new MatchingPolicy(), new PipelineOptions(), _time, NullLogger<MatchDocumentHandler>.Instance);
    }

    public void Dispose() => _rejections.Dispose();

    private static MatchDocumentCommand Delivery(int receiveCount, Guid? documentId = null, string etag = "etag-1")
    {
        var id = documentId ?? DocumentId;
        return new MatchDocumentCommand(
            new DocumentExtractedMessage(id, SubmissionId, "test-documents", Document.BuildStorageKey(SubmissionId, id), etag, Now), receiveCount);
    }

    private static string MatchKey(Guid? documentId = null, string etag = "etag-1") =>
        IdempotencyKey.Compute(
            "test-documents", Document.BuildStorageKey(SubmissionId, documentId ?? DocumentId), etag, ProcessingStage.Match);

    private async Task SeedExtractedAsync(string text, Guid? documentId = null)
    {
        var id = documentId ?? DocumentId;
        await _ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = id,
                SubmissionId = SubmissionId,
                Status = LedgerStatus.Extracted,
                Bucket = "test-documents",
                StorageKey = Document.BuildStorageKey(SubmissionId, id),
                UpdatedAt = Now,
                ExtractionResultJson = JsonSerializer.Serialize(
                    DeterministicDocumentExtractor.Parse(text), ExtractDocumentHandler.ResultJsonOptions),
            },
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_happy_path_invoice_is_matched_and_the_ledger_is_COMPLETED()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        var invoice = _settlement.Invoices.Should().ContainSingle().Subject;
        invoice.Should().BeEquivalentTo(new
        {
            Reference = "INV-8841",
            IssuerName = "Wascana Plains Grain Co-operative",
            IssuerCounterpartyId = WascanaId,
            ContractId = _contract.Id,
            DeliveryId = _delivery.Id,
            DocumentId,
            SubmissionId,
            Amount = 288_000.00m,
            Currency = "CAD",
            Quantity = 400m,
            QuantityUnit = "tonne",
            Status = InvoiceStatus.Matched,
            CreatedAt = Now,
        });
        invoice.Discrepancies.Should().BeEmpty();
        _settlement.Audit.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Actor = AuditEntry.MatchWorker,
            Action = AuditActions.InvoiceMatched,
            EntityType = AuditActions.InvoiceEntity,
            EntityId = invoice.Id,
            Detail = "INV-8841 matched contract CTR-1042.",
        });

        var item = _ledger.Single(DocumentId);
        item.Status.Should().Be(LedgerStatus.Completed);
        item.IdempotencyKey.Should().Be(MatchKey());
        item.Attempts.Should().ContainSingle().Which.Should().Be(new LedgerAttempt(Now, ProcessingStage.Match, AttemptOutcome.Succeeded, 1));
        _idempotency.CompletedKeys.Should().Equal(MatchKey());
    }

    [Fact]
    public async Task The_same_message_twice_creates_exactly_one_invoice_and_counts_one_rejection()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        var before = _ledger.Single(DocumentId);
        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _settlement.Invoices.Should().ContainSingle();
        _settlement.Audit.Should().ContainSingle();
        _rejections.Count(ProcessingStage.Match).Should().Be(1);
        _ledger.Single(DocumentId).Should().BeSameAs(before, "a duplicate delivery writes nothing, not even an attempt");
    }

    [Fact]
    public async Task Each_delivery_is_counted_once_with_its_outcome()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _metrics.Total(PipelineMetricNames.DocumentsProcessed, "Match").Should().Be(1);
        _metrics.Total(PipelineMetricNames.DocumentsFailed, "Match").Should().Be(0);
        _metrics.Outcomes("Match").Should().Equal("succeeded", "duplicate");
    }

    [Fact]
    public async Task While_another_delivery_holds_the_claim_the_message_goes_back_to_the_queue_untouched()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);
        var before = _ledger.Single(DocumentId);
        _idempotency.Hold(MatchKey());

        var deliver = () => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<WorkInProgressException>();
        _settlement.Invoices.Should().BeEmpty();
        _ledger.Single(DocumentId).Should().BeSameAs(before);
        _rejections.Count(ProcessingStage.Match).Should().Be(0);
        _idempotency.HeldKeys.Should().Equal([MatchKey()], "the claim of the other delivery is not released");
    }

    [Fact]
    public async Task After_the_idempotency_record_expired_the_unique_rule_still_stops_a_second_invoice()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);
        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        _idempotency.Expire(MatchKey());

        await _handler.HandleAsync(Delivery(2), TestContext.Current.CancellationToken);

        _settlement.Invoices.Should().ContainSingle();
        _settlement.Audit.Should().ContainSingle();
        _rejections.Count(ProcessingStage.Match).Should().Be(1);
        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.Completed);
    }

    [Fact]
    public async Task The_same_invoice_uploaded_again_as_another_document_adds_no_second_invoice()
    {
        var second = Guid.Parse("d0c00000-0000-4000-8000-000000000002");
        await SeedExtractedAsync(SampleText.CommercialInvoice);
        await SeedExtractedAsync(SampleText.CommercialInvoice, second);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        await _handler.HandleAsync(Delivery(1, second, "etag-2"), TestContext.Current.CancellationToken);

        _settlement.Invoices.Should().ContainSingle().Which.DocumentId.Should().Be(DocumentId);
        _rejections.Count(ProcessingStage.Match).Should().Be(1);
        _ledger.Single(second).Status.Should().Be(LedgerStatus.Completed);
    }

    [Fact]
    public async Task An_invoice_that_disagrees_with_the_realized_delivery_is_held_and_needs_attention()
    {
        _delivery.Realize(392m, new DateOnly(2026, 11, 18));
        await SeedExtractedAsync(SampleText.CommercialInvoice);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        var invoice = _settlement.Invoices.Should().ContainSingle().Subject;
        invoice.Status.Should().Be(InvoiceStatus.Held);
        invoice.Discrepancies.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Type = DiscrepancyType.QuantityMismatch,
            Expected = "392 tonne",
            Actual = "400 tonne",
            Status = DiscrepancyStatus.Open,
        });
        _settlement.Audit.Should().ContainSingle().Which.Action.Should().Be(AuditActions.InvoiceHeld);
        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.NeedsAttention);
        _idempotency.CompletedKeys.Should().Equal([MatchKey()], "a held invoice is finished work for the worker");
    }

    [Fact]
    public async Task An_invoice_for_an_unknown_contract_is_held_with_a_missing_contract_discrepancy()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice
            .Replace("CTR-1042", "CTR-9999", StringComparison.Ordinal)
            .Replace("Wascana Plains Grain Co-operative", "Unknown Trading SA", StringComparison.Ordinal));

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        var invoice = _settlement.Invoices.Should().ContainSingle().Subject;
        invoice.Status.Should().Be(InvoiceStatus.Held);
        invoice.ContractId.Should().BeNull();
        invoice.IssuerKey.Should().Be("name:UNKNOWNTRADINGSA");
        invoice.Discrepancies.Should().ContainSingle().Which.Type.Should().Be(DiscrepancyType.MissingContract);
        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.NeedsAttention);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Bills_of_lading_and_packing_lists_complete_without_an_invoice(bool billOfLading)
    {
        await SeedExtractedAsync(billOfLading ? SampleText.BillOfLading : SampleText.PackingList);

        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        _settlement.Invoices.Should().BeEmpty();
        _settlement.Audit.Should().BeEmpty();
        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.Completed);
    }

    [Fact]
    public async Task A_database_failure_is_retried_and_ends_NEEDS_ATTENTION_on_the_last_delivery()
    {
        await SeedExtractedAsync(SampleText.CommercialInvoice);
        _settlement.FailWrites = true;

        for (var receiveCount = 1; receiveCount <= 3; receiveCount++)
        {
            var deliver = () => _handler.HandleAsync(Delivery(receiveCount), TestContext.Current.CancellationToken);
            await deliver.Should().ThrowAsync<InvalidOperationException>("the queue must redeliver the message");
            _ledger.Single(DocumentId).Status.Should().Be(receiveCount < 3 ? LedgerStatus.Matching : LedgerStatus.NeedsAttention);
            _idempotency.HeldKeys.Should().BeEmpty("a failed attempt gives the claim back");
        }

        _ledger.Single(DocumentId).Attempts.Should().HaveCount(3).And.OnlyContain(a =>
            a.Stage == ProcessingStage.Match && a.Outcome == AttemptOutcome.Failed && a.Error!.StartsWith("InvalidOperationException"));
        _rejections.Count(ProcessingStage.Match).Should().Be(0);

        _settlement.FailWrites = false;
        await _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);
        _settlement.Invoices.Should().ContainSingle("a redrive after the fault is fixed still works");
        _ledger.Single(DocumentId).Status.Should().Be(LedgerStatus.Completed);
    }

    [Fact]
    public async Task A_document_without_an_extraction_result_is_a_failed_attempt()
    {
        var deliver = () => _handler.HandleAsync(Delivery(1), TestContext.Current.CancellationToken);

        await deliver.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no extraction result*");
        _ledger.Single(DocumentId).Attempts.Should().ContainSingle().Which.Outcome.Should().Be(AttemptOutcome.Failed);
    }
}
