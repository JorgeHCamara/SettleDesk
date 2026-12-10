using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Submissions;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class CreateSubmissionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid PriyaId = Guid.Parse("05e75000-0000-4000-8000-000000000002");

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly ISubmissionRepository _submissions = Substitute.For<ISubmissionRepository>();
    private readonly List<Submission> _saved = [];
    private readonly CreateSubmissionHandler _handler;

    public CreateSubmissionHandlerTests()
    {
        _submissions.AddAsync(Arg.Do<Submission>(_saved.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        _handler = new CreateSubmissionHandler(
            new CreateSubmissionCommandValidator(),
            _submissions,
            _store,
            _ledger,
            new FixedTimeProvider(Now),
            NullLogger<CreateSubmissionHandler>.Instance);
    }

    private static UploadedFile Pdf(string name, string body = "%PDF-1.4 sample") =>
        new(name, body.Length, new MemoryStream(System.Text.Encoding.ASCII.GetBytes(body)));

    private Task<CreateSubmissionResult> SubmitAsync(params UploadedFile[] files) =>
        _handler.HandleAsync(new CreateSubmissionCommand(PriyaId, "ctr-1042", files), TestContext.Current.CancellationToken);

    [Fact]
    public async Task Three_documents_are_recorded_stored_and_RECEIVED()
    {
        var result = await SubmitAsync(Pdf("bill-of-lading.pdf"), Pdf("invoice.pdf"), Pdf("packing-list.PDF"));

        result.Succeeded.Should().BeTrue();
        var submission = _saved.Should().ContainSingle().Subject;
        submission.Id.Should().Be(result.SubmissionId!.Value);
        submission.ContractReference.Should().Be("CTR-1042");
        submission.SubmittedByUserId.Should().Be(PriyaId);
        submission.Documents.Should().HaveCount(3);
        submission.Documents.Select(d => d.Id).Should().OnlyHaveUniqueItems();

        _store.Keys.Should().BeEquivalentTo(submission.Documents.Select(d => d.StorageKey));
        foreach (var document in submission.Documents)
        {
            var item = _ledger.Single(document.Id);
            item.Status.Should().Be(LedgerStatus.Received);
            item.SubmissionId.Should().Be(submission.Id);
            item.Bucket.Should().Be(_store.Bucket);
            item.StorageKey.Should().Be(document.StorageKey);
            item.Attempts.Should().ContainSingle().Which.Should().Be(
                new LedgerAttempt(Now, ProcessingStage.Upload, AttemptOutcome.Succeeded));
        }
    }

    [Fact]
    public async Task The_whole_file_is_stored_even_though_its_header_was_read_first()
    {
        await SubmitAsync(Pdf("invoice.pdf", "%PDF-1.4 the full body"));

        var stored = await _store.ReadAsync(_saved[0].Documents[0].StorageKey, TestContext.Current.CancellationToken);
        System.Text.Encoding.ASCII.GetString(stored.Bytes.Span).Should().Be("%PDF-1.4 the full body");
    }

    public static TheoryData<string, UploadedFile[]> InvalidUploads() => new()
    {
        { "Files", [] },
        { "Files", [Pdf("1.pdf"), Pdf("2.pdf"), Pdf("3.pdf"), Pdf("4.pdf")] },
        { "Files[0].FileName", [Pdf("notes.txt")] },
        { "Files[0].Length", [new UploadedFile("empty.pdf", 0, new MemoryStream())] },
        { "Files[1].Length", [Pdf("ok.pdf"), new UploadedFile("huge.pdf", CreateSubmissionCommandValidator.MaxFileBytes + 1, new MemoryStream([1]))] },
        { "Files[1]", [Pdf("ok.pdf"), Pdf("renamed-image.pdf", "GIF89a not a pdf")] },
        { "Files[0]", [Pdf("short.pdf", "%PD")] },
    };

    [Theory]
    [MemberData(nameof(InvalidUploads))]
    public async Task An_invalid_upload_is_rejected_before_anything_is_written(string errorKey, UploadedFile[] files)
    {
        var result = await SubmitAsync(files);

        result.Succeeded.Should().BeFalse();
        result.ValidationErrors.Should().ContainKey(errorKey);
        _saved.Should().BeEmpty();
        _store.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_contract_reference_that_is_too_long_is_rejected()
    {
        var result = await _handler.HandleAsync(
            new CreateSubmissionCommand(PriyaId, new string('X', 33), [Pdf("invoice.pdf")]), TestContext.Current.CancellationToken);

        result.ValidationErrors.Should().ContainKey("ContractReference");
    }

    [Fact]
    public async Task A_storage_failure_marks_the_document_NEEDS_ATTENTION_and_fails_the_upload()
    {
        _store.FailWrites = true;

        var submit = () => SubmitAsync(Pdf("invoice.pdf"));

        (await submit.Should().ThrowAsync<DocumentIntakeException>()).WithMessage("Object storage did not accept invoice.pdf.");
        var item = _ledger.Single(_saved[0].Documents[0].Id);
        item.Status.Should().Be(LedgerStatus.NeedsAttention);
        item.Attempts.Should().ContainSingle().Which.Should().Match<LedgerAttempt>(a =>
            a.Stage == ProcessingStage.Upload && a.Outcome == AttemptOutcome.Failed && a.Error == "The file could not be stored.");
    }

    [Fact]
    public async Task A_ledger_failure_stops_the_upload_before_the_file_is_stored()
    {
        _ledger.FailWrites = true;

        var submit = () => SubmitAsync(Pdf("invoice.pdf"));

        (await submit.Should().ThrowAsync<DocumentIntakeException>()).WithMessage("The ledger did not accept invoice.pdf.");
        _store.Keys.Should().BeEmpty("a stored file would start a pipeline run with no ledger item");
    }
}
