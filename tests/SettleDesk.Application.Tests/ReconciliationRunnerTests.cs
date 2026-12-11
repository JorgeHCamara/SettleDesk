using Microsoft.Extensions.Logging.Abstractions;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class ReconciliationRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);

    private readonly FakeSource _source = new();
    private readonly FakeReportStore _reports = new();
    private readonly RecordingMetrics _metrics = new();
    private readonly ReconciliationRunner _runner;

    public ReconciliationRunnerTests()
    {
        _runner = new ReconciliationRunner(
            _source, _reports, new ReconciliationPolicy(), _metrics, new FixedTimeProvider(Now),
            NullLogger<ReconciliationRunner>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reconcile_saves_what_it_found_on_a_running_report()
    {
        var response = await _runner.ReconcileAsync("run-1", Ct);

        var report = _reports.Reports.Should().ContainSingle().Subject;
        report.RunId.Should().Be("run-1");
        report.Status.Should().Be(ReconciliationStatus.Running);
        report.ComparedAt.Should().Be(Now);
        report.DeliveriesChecked.Should().Be(1);
        report.Leftovers.Should().ContainSingle().Which.Kind.Should().Be(LeftoverKind.DeliveryOverdue);
        response.Should().Be(new ReconcileResponse("run-1", report.Id, "Running", 1));
    }

    [Fact]
    public async Task A_retried_reconcile_step_does_not_compare_or_write_again()
    {
        var first = await _runner.ReconcileAsync("run-1", Ct);

        var second = await _runner.ReconcileAsync("run-1", Ct);

        second.Should().Be(first);
        _reports.Reports.Should().ContainSingle();
        _source.Reads.Should().Be(1);
    }

    [Fact]
    public async Task Two_deliveries_of_the_same_step_end_with_one_report()
    {
        // The other delivery inserts its report between this one's lookup and its insert.
        _reports.AddBeforeNextInsert(new ReconciliationReport(Guid.NewGuid(), "run-1", Now));

        var response = await _runner.ReconcileAsync("run-1", Ct);

        var report = _reports.Reports.Should().ContainSingle().Subject;
        response.ReportId.Should().Be(report.Id);
        report.ComparedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Report_completes_the_run_and_counts_it_once()
    {
        await _runner.ReconcileAsync("run-1", Ct);

        var first = await _runner.ReportAsync("run-1", Ct);
        var second = await _runner.ReportAsync("run-1", Ct);

        first.Status.Should().Be("Completed");
        second.Should().Be(first);
        _reports.Reports.Single().CompletedAt.Should().Be(Now);
        _metrics.Counts.Should().ContainSingle(count =>
            count.Name == ReconciliationMetricNames.Runs && count.Tags[ReconciliationMetricNames.OutcomeTag] == "completed");
    }

    [Fact]
    public async Task Report_without_a_reconcile_step_is_an_error()
    {
        var act = () => _runner.ReportAsync("run-unknown", Ct);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Fail_records_the_reason_on_the_runs_report()
    {
        await _runner.ReconcileAsync("run-1", Ct);

        var response = await _runner.FailAsync("run-1", "States.TaskFailed", "The database did not answer.", Ct);

        response.Status.Should().Be("Failed");
        var report = _reports.Reports.Single();
        report.FailureReason.Should().Be("States.TaskFailed: The database did not answer.");
        report.LeftoverCount.Should().Be(1, "what was found before the failure stays on the report");
    }

    [Fact]
    public async Task Fail_creates_the_report_when_the_run_never_got_that_far()
    {
        var response = await _runner.FailAsync("run-2", "Lambda.Unknown", null, Ct);

        response.Status.Should().Be("Failed");
        _reports.Reports.Should().ContainSingle().Which.FailureReason.Should().Be("Lambda.Unknown");
    }

    [Fact]
    public async Task Fail_does_not_touch_a_completed_report()
    {
        await _runner.ReconcileAsync("run-1", Ct);
        await _runner.ReportAsync("run-1", Ct);

        var response = await _runner.FailAsync("run-1", "late", "noise", Ct);

        response.Status.Should().Be("Completed");
        _reports.Reports.Single().FailureReason.Should().BeNull();
    }

    private sealed class FakeSource : IReconciliationSource
    {
        public int Reads { get; private set; }

        public Task<ReconciliationSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(new ReconciliationSnapshot(
                [],
                [],
                [new DeliveryFact(Guid.NewGuid(), "CTR-1042", DeliveryStatus.Pending, new DateOnly(2026, 11, 18), 400m, null)],
                []));
        }
    }

    private sealed class FakeReportStore : IReconciliationReportStore
    {
        private ReconciliationReport? _racing;

        public List<ReconciliationReport> Reports { get; } = [];

        public void AddBeforeNextInsert(ReconciliationReport report) => _racing = report;

        public Task<ReconciliationReport?> FindByRunIdAsync(string runId, CancellationToken cancellationToken) =>
            Task.FromResult(Reports.SingleOrDefault(report => report.RunId == runId));

        public Task<bool> TryAddAsync(ReconciliationReport report, CancellationToken cancellationToken)
        {
            if (_racing is { } racing)
            {
                Reports.Add(racing);
                _racing = null;
            }

            if (Reports.Any(existing => existing.RunId == report.RunId))
            {
                return Task.FromResult(false);
            }

            Reports.Add(report);
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ReconciliationReportSummaryDto>> ListAsync(int take, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ReconciliationReportDto?> FindAsync(Guid reportId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
