using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Application.Tests;

public sealed class LedgerStatisticsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 18, 12, 0, 0, TimeSpan.Zero);

    private static LedgerItem Item(LedgerStatus status, DateTimeOffset updatedAt, params LedgerAttempt[] attempts) => new()
    {
        DocumentId = Guid.NewGuid(),
        SubmissionId = Guid.NewGuid(),
        Status = status,
        Bucket = "b",
        StorageKey = "k",
        UpdatedAt = updatedAt,
        Attempts = attempts,
    };

    [Fact]
    public void Every_status_is_counted_and_statuses_without_documents_are_zero()
    {
        var statistics = LedgerStatistics.From(
        [
            Item(LedgerStatus.Completed, Noon),
            Item(LedgerStatus.Completed, Noon),
            Item(LedgerStatus.NeedsAttention, Noon),
        ]);

        statistics.ByStatus.Should().HaveCount(Enum.GetValues<LedgerStatus>().Length, "a series must not disappear when its count is zero");
        statistics.ByStatus[LedgerStatus.Completed].Should().Be(2);
        statistics.ByStatus[LedgerStatus.NeedsAttention].Should().Be(1);
        statistics.ByStatus[LedgerStatus.Received].Should().Be(0);
        statistics.OldestWaitingForExtract.Should().BeNull();
        statistics.OldestWaitingForMatch.Should().BeNull();
    }

    [Fact]
    public void A_document_waits_for_extraction_since_its_first_entry_not_since_its_last_retry()
    {
        var uploaded = Noon.AddMinutes(-10);
        var statistics = LedgerStatistics.From(
        [
            Item(
                LedgerStatus.Extracting,
                Noon.AddMinutes(-1),
                new LedgerAttempt(uploaded, ProcessingStage.Upload, AttemptOutcome.Succeeded),
                new LedgerAttempt(Noon.AddMinutes(-1), ProcessingStage.Extract, AttemptOutcome.Failed, 1, "boom")),
            Item(LedgerStatus.Received, Noon.AddMinutes(-3)),
            Item(LedgerStatus.NeedsAttention, Noon.AddHours(-5)),
        ]);

        statistics.OldestWaitingForExtract.Should().Be(uploaded);
        statistics.OldestWaitingForMatch.Should().BeNull("nothing is extracted and unmatched");
    }

    [Fact]
    public void A_document_waits_for_matching_since_it_was_extracted()
    {
        var extracted = Noon.AddMinutes(-4);
        var statistics = LedgerStatistics.From(
        [
            Item(
                LedgerStatus.Matching,
                Noon,
                new LedgerAttempt(Noon.AddMinutes(-9), ProcessingStage.Upload, AttemptOutcome.Succeeded),
                new LedgerAttempt(extracted, ProcessingStage.Extract, AttemptOutcome.Succeeded, 1)),
            Item(LedgerStatus.Extracted, Noon.AddMinutes(-2)),
            Item(LedgerStatus.Completed, Noon.AddHours(-1)),
        ]);

        statistics.OldestWaitingForMatch.Should().Be(extracted);
        statistics.OldestWaitingForExtract.Should().BeNull();
    }
}
