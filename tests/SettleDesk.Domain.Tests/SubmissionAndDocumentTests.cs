using SettleDesk.Domain.Common;
using SettleDesk.Domain.Documents;

namespace SettleDesk.Domain.Tests;

public class SubmissionAndDocumentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid PriyaId = Guid.Parse("05e75000-0000-4000-8000-000000000002");

    private static Submission NewSubmission(string? contractReference = "CTR-1042") =>
        new(Guid.NewGuid(), PriyaId, contractReference, Now);

    [Fact]
    public void A_document_takes_its_uploader_time_and_storage_key_from_the_submission()
    {
        var submission = NewSubmission();
        var documentId = Guid.NewGuid();

        var document = submission.AddDocument(documentId, "  invoice.pdf ", "application/pdf", 1670);

        document.SubmissionId.Should().Be(submission.Id);
        document.FileName.Should().Be("invoice.pdf");
        document.UploadedByUserId.Should().Be(PriyaId);
        document.UploadedAt.Should().Be(Now);
        document.Type.Should().Be(DocumentType.Unknown);
        document.StorageKey.Should().Be($"incoming/{submission.Id:D}/{documentId:D}.pdf");
        submission.Documents.Should().ContainSingle().Which.Should().BeSameAs(document);
    }

    [Fact]
    public void A_submission_holds_at_most_three_documents()
    {
        var submission = NewSubmission();
        for (var i = 0; i < Submission.MaxDocuments; i++)
        {
            submission.AddDocument(Guid.NewGuid(), $"doc-{i}.pdf", "application/pdf", 100);
        }

        var addFourth = () => submission.AddDocument(Guid.NewGuid(), "doc-4.pdf", "application/pdf", 100);

        addFourth.Should().Throw<DomainException>().WithMessage("*at most 3 documents*");
    }

    [Fact]
    public void The_same_document_cannot_be_added_twice()
    {
        var submission = NewSubmission();
        var documentId = Guid.NewGuid();
        submission.AddDocument(documentId, "invoice.pdf", "application/pdf", 100);

        var addAgain = () => submission.AddDocument(documentId, "invoice.pdf", "application/pdf", 100);

        addAgain.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData(" ctr-1042 ", "CTR-1042")]
    public void The_contract_reference_is_optional_and_normalised(string? given, string? expected)
    {
        NewSubmission(given).ContractReference.Should().Be(expected);
    }

    [Fact]
    public void Invalid_values_are_rejected()
    {
        var submission = NewSubmission();

        ((Action)(() => _ = new Submission(Guid.Empty, PriyaId, null, Now))).Should().Throw<DomainException>();
        ((Action)(() => _ = new Submission(Guid.NewGuid(), Guid.Empty, null, Now))).Should().Throw<DomainException>();
        ((Action)(() => _ = new Submission(Guid.NewGuid(), PriyaId, new string('X', 33), Now))).Should().Throw<DomainException>();
        ((Action)(() => submission.AddDocument(Guid.Empty, "a.pdf", "application/pdf", 1))).Should().Throw<DomainException>();
        ((Action)(() => submission.AddDocument(Guid.NewGuid(), " ", "application/pdf", 1))).Should().Throw<DomainException>();
        ((Action)(() => submission.AddDocument(Guid.NewGuid(), "a.pdf", "", 1))).Should().Throw<DomainException>();
        ((Action)(() => submission.AddDocument(Guid.NewGuid(), "a.pdf", "application/pdf", 0))).Should().Throw<DomainException>();
        ((Action)(() => submission.AddDocument(Guid.NewGuid(), new string('a', 256), "application/pdf", 1))).Should().Throw<DomainException>();
    }

    [Fact]
    public void A_storage_key_round_trips_to_its_ids()
    {
        var submissionId = Guid.NewGuid();
        var documentId = Guid.NewGuid();

        Document.TryParseStorageKey(Document.BuildStorageKey(submissionId, documentId), out var parsedSubmission, out var parsedDocument)
            .Should().BeTrue();

        parsedSubmission.Should().Be(submissionId);
        parsedDocument.Should().Be(documentId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("incoming/")]
    [InlineData("incoming/5b3f1c2e-0000-4000-8000-000000000001.pdf")]
    [InlineData("incoming/5b3f1c2e-0000-4000-8000-000000000001/d0c5e7a1-0000-4000-8000-000000000001.txt")]
    [InlineData("incoming/5b3f1c2e-0000-4000-8000-000000000001/d0c5e7a1-0000-4000-8000-000000000001.pdf/extra")]
    [InlineData("incoming/5b3f1c2e00004000800000000000001/d0c5e7a1-0000-4000-8000-000000000001.pdf")]
    [InlineData("incoming/00000000-0000-0000-0000-000000000000/d0c5e7a1-0000-4000-8000-000000000001.pdf")]
    [InlineData("processed/5b3f1c2e-0000-4000-8000-000000000001/d0c5e7a1-0000-4000-8000-000000000001.pdf")]
    [InlineData("Incoming/5b3f1c2e-0000-4000-8000-000000000001/d0c5e7a1-0000-4000-8000-000000000001.pdf")]
    public void A_key_that_was_not_built_for_an_upload_does_not_parse(string? key)
    {
        Document.TryParseStorageKey(key, out _, out _).Should().BeFalse();
    }
}
