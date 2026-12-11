using NSubstitute;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Submissions;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class DocumentStatusReaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);

    private readonly InMemoryLedger _ledger = new();
    private readonly ISubmissionRepository _submissions = Substitute.For<ISubmissionRepository>();
    private readonly Submission _submission = new(Guid.NewGuid(), Guid.NewGuid(), "CTR-1042", Now);
    private readonly DocumentStatusReader _reader;

    public DocumentStatusReaderTests()
    {
        _submission.AddDocument(Guid.NewGuid(), "packing-list.pdf", "application/pdf", 1629);
        _submission.AddDocument(Guid.NewGuid(), "invoice.pdf", "application/pdf", 1670);
        _submissions.FindAsync(_submission.Id, Arg.Any<CancellationToken>()).Returns(_submission);
        foreach (var document in _submission.Documents)
        {
            _submissions.FindDocumentAsync(document.Id, Arg.Any<CancellationToken>()).Returns(document);
        }

        _reader = new DocumentStatusReader(_submissions, _ledger);
    }

    private Document Invoice => _submission.Documents.Single(d => d.FileName == "invoice.pdf");

    [Fact]
    public async Task A_document_shows_its_ledger_status_attempts_and_extracted_fields()
    {
        await _ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = Invoice.Id,
                SubmissionId = _submission.Id,
                NewStatus = LedgerStatus.Extracted,
                ExtractionResultJson = """{"documentType":"CommercialInvoice","documentReference":"INV-8841","currency":"CAD","totalAmount":288000.00,"quantity":400,"quantityUnit":"tonne","documentDate":"2026-10-22","parties":{"seller":"Wascana Plains Grain Co-operative"}}""",
                Attempt = new LedgerAttempt(Now.AddSeconds(4), ProcessingStage.Extract, AttemptOutcome.Succeeded, 1),
            },
            TestContext.Current.CancellationToken);

        var dto = await _reader.GetDocumentAsync(Invoice.Id, TestContext.Current.CancellationToken);

        dto!.Status.Should().Be("EXTRACTED");
        dto.FileName.Should().Be("invoice.pdf");
        dto.SizeBytes.Should().Be(1670);
        dto.UpdatedAt.Should().Be(Now.AddSeconds(4));
        dto.Attempts.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Stage = "Extract", Outcome = "Succeeded", ReceiveCount = 1, Error = (string?)null });
        dto.Extraction!.DocumentReference.Should().Be("INV-8841");
        dto.Extraction.TotalAmount.Should().Be(288_000.00m);
        dto.Extraction.DocumentDate.Should().Be(new DateOnly(2026, 10, 22));
        dto.Extraction.Parties.Seller.Should().Be("Wascana Plains Grain Co-operative");
    }

    [Fact]
    public async Task A_document_without_a_ledger_item_needs_attention()
    {
        var dto = await _reader.GetDocumentAsync(Invoice.Id, TestContext.Current.CancellationToken);

        dto!.Status.Should().Be("NEEDS_ATTENTION");
        dto.UpdatedAt.Should().Be(Now);
        dto.Attempts.Should().BeEmpty();
        dto.Extraction.Should().BeNull();
    }

    [Fact]
    public async Task A_submission_lists_its_documents_by_file_name()
    {
        var dto = await _reader.GetSubmissionAsync(_submission.Id, TestContext.Current.CancellationToken);

        dto!.ContractReference.Should().Be("CTR-1042");
        dto.Documents.Select(d => d.FileName).Should().Equal("invoice.pdf", "packing-list.pdf");
    }

    [Fact]
    public async Task Unknown_ids_return_nothing()
    {
        (await _reader.GetDocumentAsync(Guid.NewGuid(), TestContext.Current.CancellationToken)).Should().BeNull();
        (await _reader.GetSubmissionAsync(Guid.NewGuid(), TestContext.Current.CancellationToken)).Should().BeNull();
    }
}
