using SettleDesk.Domain.Common;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Domain.Tests;

public class ReconcilerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);
    private static readonly ReconciliationPolicy Policy = new();

    private static InvoiceFact Invoice(
        InvoiceStatus status,
        Guid? deliveryId = null,
        int openDiscrepancies = 0,
        DateTimeOffset? createdAt = null,
        string reference = "INV-8841") =>
        new(Guid.NewGuid(), reference, status, 288_000.00m, 400m, "CAD", deliveryId, createdAt ?? Now.AddHours(-1), openDiscrepancies);

    private static DeliveryFact Delivery(DeliveryStatus status, DateOnly plannedArrival, decimal? realized = null) =>
        new(Guid.NewGuid(), "CTR-1042", status, plannedArrival, 400m, realized);

    private static IReadOnlyList<Leftover> Find(
        IReadOnlyList<InvoiceFact>? invoices = null,
        IReadOnlyList<SettlementLineFact>? lines = null,
        IReadOnlyList<DeliveryFact>? deliveries = null,
        IReadOnlyList<DocumentFact>? documents = null) =>
        Reconciler.FindLeftovers(
            new ReconciliationSnapshot(invoices ?? [], lines ?? [], deliveries ?? [], documents ?? []), Now, Policy);

    [Fact]
    public void Nothing_to_compare_leaves_nothing_over()
    {
        Find().Should().BeEmpty();
    }

    [Fact]
    public void A_released_invoice_with_its_settlement_line_and_delivery_agrees()
    {
        var delivery = Delivery(DeliveryStatus.Realized, new DateOnly(2026, 11, 18), realized: 400m);
        var invoice = Invoice(InvoiceStatus.Released, delivery.Id);
        var line = new SettlementLineFact(Guid.NewGuid(), invoice.Id, invoice.Amount, invoice.Quantity, invoice.Currency);
        var document = new DocumentFact(Guid.NewGuid(), LedgerStatus.Completed, Now.AddDays(-3));

        Find([invoice], [line], [delivery], [document]).Should().BeEmpty();
    }

    [Fact]
    public void An_invoice_on_hold_is_left_over_with_its_open_discrepancies()
    {
        var invoice = Invoice(InvoiceStatus.Held, openDiscrepancies: 1);

        var leftover = Find([invoice]).Should().ContainSingle().Subject;

        leftover.Kind.Should().Be(LeftoverKind.HeldInvoice);
        leftover.EntityId.Should().Be(invoice.Id);
        leftover.Reference.Should().Be("INV-8841");
        leftover.Detail.Should().Be("CAD 288,000.00 is on hold with 1 open discrepancy(ies).");
    }

    [Fact]
    public void A_matched_invoice_is_left_over_only_after_the_release_window()
    {
        var fresh = Invoice(InvoiceStatus.Matched, createdAt: Now.AddDays(-1), reference: "INV-1");
        var old = Invoice(InvoiceStatus.Matched, createdAt: Now.AddDays(-3), reference: "INV-2");

        var leftover = Find([fresh, old]).Should().ContainSingle().Subject;

        leftover.Kind.Should().Be(LeftoverKind.UnreleasedInvoice);
        leftover.Reference.Should().Be("INV-2");
    }

    [Fact]
    public void A_released_invoice_without_a_settlement_line_is_left_over()
    {
        var invoice = Invoice(InvoiceStatus.Released);

        Find([invoice]).Should().ContainSingle()
            .Which.Kind.Should().Be(LeftoverKind.ReleasedWithoutSettlementLine);
    }

    [Fact]
    public void A_settlement_line_that_differs_from_its_invoice_is_left_over()
    {
        var invoice = Invoice(InvoiceStatus.Released);
        var line = new SettlementLineFact(Guid.NewGuid(), invoice.Id, 282_240.00m, 392m, "CAD");

        var leftover = Find([invoice], [line]).Should().ContainSingle().Subject;

        leftover.Kind.Should().Be(LeftoverKind.SettlementLineMismatch);
        leftover.EntityId.Should().Be(line.Id);
        leftover.Detail.Should().Be("Settled CAD 282,240.00 for 392; the invoice says CAD 288,000.00 for 400.");
    }

    [Fact]
    public void A_settlement_line_without_an_invoice_is_an_orphan()
    {
        // The case foreign keys stop on SQL Server and nothing stops on Aurora DSQL.
        var line = new SettlementLineFact(Guid.NewGuid(), Guid.NewGuid(), 100m, 1m, "CAD");

        Find(lines: [line]).Should().ContainSingle()
            .Which.Kind.Should().Be(LeftoverKind.OrphanSettlementLine);
    }

    [Fact]
    public void A_settlement_line_for_an_invoice_that_is_not_released_is_an_orphan()
    {
        var invoice = Invoice(InvoiceStatus.Matched);
        var line = new SettlementLineFact(Guid.NewGuid(), invoice.Id, invoice.Amount, invoice.Quantity, invoice.Currency);

        Find([invoice], [line]).Should().ContainSingle()
            .Which.Kind.Should().Be(LeftoverKind.OrphanSettlementLine);
    }

    [Fact]
    public void A_delivery_that_arrived_without_an_invoice_is_left_over()
    {
        var delivery = Delivery(DeliveryStatus.Realized, new DateOnly(2026, 11, 18), realized: 392m);

        var leftover = Find(deliveries: [delivery]).Should().ContainSingle().Subject;

        leftover.Kind.Should().Be(LeftoverKind.DeliveredNotInvoiced);
        leftover.Reference.Should().Be("CTR-1042");
        leftover.Detail.Should().StartWith("392 arrived for CTR-1042");
    }

    [Theory]
    [InlineData(2026, 12, 7, false)] // three days ago: still inside the window
    [InlineData(2026, 12, 6, true)]
    [InlineData(2026, 11, 18, true)]
    [InlineData(2026, 12, 15, false)]
    public void A_pending_delivery_is_overdue_three_days_after_its_planned_arrival(int year, int month, int day, bool overdue)
    {
        var delivery = Delivery(DeliveryStatus.Pending, new DateOnly(year, month, day));

        var leftovers = Find(deliveries: [delivery]);

        leftovers.Any(leftover => leftover.Kind == LeftoverKind.DeliveryOverdue).Should().Be(overdue);
    }

    [Fact]
    public void Documents_that_did_not_finish_are_left_over()
    {
        var needsAttention = new DocumentFact(Guid.NewGuid(), LedgerStatus.NeedsAttention, Now.AddMinutes(-1));
        var stuck = new DocumentFact(Guid.NewGuid(), LedgerStatus.Extracting, Now.AddHours(-2));
        var onItsWay = new DocumentFact(Guid.NewGuid(), LedgerStatus.Received, Now.AddMinutes(-5));
        var quarantined = new DocumentFact(Guid.NewGuid(), LedgerStatus.Quarantined, Now.AddDays(-9));

        var leftovers = Find(documents: [needsAttention, stuck, onItsWay, quarantined]);

        leftovers.Should().OnlyContain(leftover => leftover.Kind == LeftoverKind.StuckDocument);
        leftovers.Select(leftover => leftover.EntityId).Should().BeEquivalentTo([needsAttention.DocumentId, stuck.DocumentId]);
    }
}

public class ReconciliationReportTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 6, 0, 0, TimeSpan.Zero);

    private static readonly ReconciliationSnapshot Snapshot = new(
        [new InvoiceFact(Guid.NewGuid(), "INV-8841", InvoiceStatus.Held, 288_000m, 400m, "CAD", null, Start, 1)], [], [], []);

    private static readonly IReadOnlyList<Leftover> Leftovers =
        [new(LeftoverKind.HeldInvoice, "Invoice", Guid.NewGuid(), "INV-8841", "On hold.")];

    [Fact]
    public void A_new_report_is_running_and_empty()
    {
        var report = new ReconciliationReport(Guid.NewGuid(), "manual-1", Start);

        report.Status.Should().Be(ReconciliationStatus.Running);
        report.ComparedAt.Should().BeNull();
        report.Leftovers.Should().BeEmpty();
    }

    [Fact]
    public void Findings_are_recorded_and_then_the_report_is_completed()
    {
        var report = new ReconciliationReport(Guid.NewGuid(), "manual-1", Start);

        report.RecordFindings(Snapshot, Leftovers, Start.AddSeconds(2));
        report.Complete(Start.AddSeconds(3));

        report.Status.Should().Be(ReconciliationStatus.Completed);
        report.InvoicesChecked.Should().Be(1);
        report.LeftoverCount.Should().Be(1);
        report.Leftovers.Should().Equal(Leftovers);
        report.CompletedAt.Should().Be(Start.AddSeconds(3));
    }

    [Fact]
    public void A_report_is_not_completed_before_its_findings_are_recorded()
    {
        var report = new ReconciliationReport(Guid.NewGuid(), "manual-1", Start);

        var act = () => report.Complete(Start);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_completed_report_does_not_change()
    {
        var report = new ReconciliationReport(Guid.NewGuid(), "manual-1", Start);
        report.RecordFindings(Snapshot, Leftovers, Start);
        report.Complete(Start.AddSeconds(1));

        report.Complete(Start.AddHours(1));
        report.Fail("late failure", Start.AddHours(1));
        var record = () => report.RecordFindings(Snapshot, [], Start.AddHours(1));

        report.Status.Should().Be(ReconciliationStatus.Completed);
        report.CompletedAt.Should().Be(Start.AddSeconds(1));
        report.FailureReason.Should().BeNull();
        record.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_failure_keeps_its_reason_and_a_retry_can_still_succeed()
    {
        var report = new ReconciliationReport(Guid.NewGuid(), "manual-1", Start);

        report.Fail(new string('x', 1500), Start.AddSeconds(1));

        report.Status.Should().Be(ReconciliationStatus.Failed);
        report.FailureReason.Should().HaveLength(ReconciliationReport.FailureReasonMaxLength);

        report.RecordFindings(Snapshot, Leftovers, Start.AddSeconds(5));
        report.Complete(Start.AddSeconds(6));

        report.Status.Should().Be(ReconciliationStatus.Completed);
        report.FailureReason.Should().BeNull();
    }

    [Fact]
    public void The_run_id_is_required()
    {
        var act = () => new ReconciliationReport(Guid.NewGuid(), " ", Start);

        act.Should().Throw<DomainException>();
    }
}
