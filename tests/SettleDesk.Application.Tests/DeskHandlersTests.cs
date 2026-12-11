using SettleDesk.Application.Processing;
using SettleDesk.Application.Settlement;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class DeskHandlersTests
{
    private const string Sofia = "sofia@harbourandgrain.test";
    private const string Marcus = "marcus@settledesk.test";

    private static readonly DateTimeOffset Now = new(2026, 11, 20, 13, 0, 0, TimeSpan.Zero);

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemorySettlementRepository _settlement = new();
    private readonly FixedTimeProvider _time = new(Now);
    private readonly Contract _contract = new(
        Guid.NewGuid(), "CTR-1042", "Canola", 400m, "tonne", 720.00m, "CAD", "CPT", Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 9, 14),
        "No. 1 Canada", 1.0m);

    private readonly Delivery _delivery;
    private readonly Invoice _invoice;

    public DeskHandlersTests()
    {
        _delivery = new Delivery(Guid.NewGuid(), _contract.Id, 400m, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, 18));
        _invoice = new Invoice(
            Guid.NewGuid(), "INV-8841", "Wascana Plains Grain Co-operative", _contract.SellerId, _contract.Id, _delivery.Id,
            Guid.NewGuid(), Guid.NewGuid(), 288_000.00m, "CAD", 400m, "tonne", Now.AddDays(-2));
        _invoice.ApplyFindings([], Now.AddDays(-2));
        _settlement.Contracts.Add(new ContractCandidate(_contract, "Wascana Plains Grain Co-operative"));
        _settlement.Deliveries.Add(_delivery);
        _settlement.Invoices.Add(_invoice);
    }

    private RealizeDeliveryHandler Realize => new(_settlement, _ledger, new MatchingPolicy(), _time);

    private ResolveDiscrepancyHandler Resolve => new(_settlement, _time);

    private ReleaseInvoiceHandler Release => new(_settlement, _ledger, _time);

    [Fact]
    public async Task Realizing_392_of_400_tonnes_holds_the_matched_invoice_with_a_quantity_mismatch()
    {
        var result = await Realize.HandleAsync(_delivery.Id, 392m, null, Sofia, TestContext.Current.CancellationToken);

        result.Outcome.Should().Be(DeskOutcome.Done);
        _delivery.RealizedQuantity.Should().Be(392m);
        _delivery.RealizedOn.Should().Be(new DateOnly(2026, 11, 20), "today is used when no date is given");
        _invoice.Status.Should().Be(InvoiceStatus.Held);
        _invoice.Discrepancies.Should().ContainSingle().Which.Type.Should().Be(DiscrepancyType.QuantityMismatch);
        _settlement.Audit.Select(a => (a.Actor, a.Action)).Should().Equal(
            (Sofia, AuditActions.DeliveryRealized), (Sofia, AuditActions.InvoiceHeld));
        _settlement.Audit[0].Detail.Should().Be("Realized 392 of 400 planned.");
        _settlement.SaveCount.Should().Be(1, "delivery, invoice and audit entries are one transaction");
        _ledger.Single(_invoice.DocumentId).Status.Should().Be(LedgerStatus.NeedsAttention);
    }

    [Fact]
    public async Task Dockage_above_the_allowance_holds_the_invoice_until_the_analyst_resolves_and_releases_it()
    {
        var ct = TestContext.Current.CancellationToken;

        var result = await Realize.HandleAsync(_delivery.Id, 400m, null, new DeliveryQuality("No. 1 Canada", 2.5m), Sofia, ct);

        result.Outcome.Should().Be(DeskOutcome.Done);
        _delivery.RealizedGrade.Should().Be("No. 1 Canada");
        _delivery.RealizedDockagePercent.Should().Be(2.5m);
        _invoice.Status.Should().Be(InvoiceStatus.Held);
        var discrepancy = _invoice.Discrepancies.Should().ContainSingle().Subject;
        discrepancy.Type.Should().Be(DiscrepancyType.QualityAdjustment);
        discrepancy.PriceAdjustmentPerUnit.Should().Be(-10.80m);
        _settlement.Audit[0].Detail.Should().Be("Realized 400 of 400 planned. Unload: grade No. 1 Canada, dockage 2.5 %.");
        _settlement.Audit[1].Detail.Should().Contain("CAD -10.80 per tonne");
        _ledger.Single(_invoice.DocumentId).Status.Should().Be(LedgerStatus.NeedsAttention);

        (await Release.HandleAsync(_invoice.Id, Marcus, ct)).Outcome.Should().Be(DeskOutcome.Rejected);
        (await Resolve.HandleAsync(discrepancy.Id, "Credit note CN-305 for CAD 4,320.00 agreed.", Marcus, ct)).Outcome.Should().Be(DeskOutcome.Done);
        (await Release.HandleAsync(_invoice.Id, Marcus, ct)).Outcome.Should().Be(DeskOutcome.Done);

        _invoice.Status.Should().Be(InvoiceStatus.Released);
        _ledger.Single(_invoice.DocumentId).Status.Should().Be(LedgerStatus.Completed);
    }

    [Fact]
    public async Task Dockage_within_the_allowance_leaves_the_invoice_matched()
    {
        await Realize.HandleAsync(
            _delivery.Id, 400m, null, new DeliveryQuality("No. 1 Canada", 0.8m), Sofia, TestContext.Current.CancellationToken);

        _invoice.Status.Should().Be(InvoiceStatus.Matched);
        _invoice.Discrepancies.Should().BeEmpty();
    }

    [Fact]
    public async Task Realizing_the_full_quantity_leaves_the_invoice_matched()
    {
        await Realize.HandleAsync(_delivery.Id, 400m, new DateOnly(2026, 11, 19), Sofia, TestContext.Current.CancellationToken);

        _delivery.RealizedOn.Should().Be(new DateOnly(2026, 11, 19));
        _invoice.Status.Should().Be(InvoiceStatus.Matched);
        _settlement.Audit.Should().ContainSingle().Which.Action.Should().Be(AuditActions.DeliveryRealized);
    }

    [Fact]
    public async Task A_delivery_is_realized_once_and_an_unknown_delivery_is_not_found()
    {
        await Realize.HandleAsync(_delivery.Id, 392m, null, Sofia, TestContext.Current.CancellationToken);

        var again = await Realize.HandleAsync(_delivery.Id, 400m, null, Sofia, TestContext.Current.CancellationToken);
        var unknown = await Realize.HandleAsync(Guid.NewGuid(), 400m, null, Sofia, TestContext.Current.CancellationToken);

        again.Outcome.Should().Be(DeskOutcome.Rejected);
        again.Error.Should().Contain("already realized");
        unknown.Outcome.Should().Be(DeskOutcome.NotFound);
        _delivery.RealizedQuantity.Should().Be(392m);
    }

    [Fact]
    public async Task Marcus_resolves_the_mismatch_with_a_note_and_releases_the_invoice()
    {
        var ct = TestContext.Current.CancellationToken;
        await Realize.HandleAsync(_delivery.Id, 392m, null, Sofia, ct);
        var discrepancy = _invoice.Discrepancies.Single();

        (await Release.HandleAsync(_invoice.Id, Marcus, ct)).Should().BeEquivalentTo(
            DeskResult.Rejected("Resolve every discrepancy before releasing the invoice."));

        var resolved = await Resolve.HandleAsync(discrepancy.Id, "Short-shipped 8 tonnes; credit note CN-221 agreed.", Marcus, ct);
        _time.Advance(TimeSpan.FromMinutes(5));
        var released = await Release.HandleAsync(_invoice.Id, Marcus, ct);

        resolved.Should().Be(DeskResult.Done(_invoice.Id));
        released.Should().Be(DeskResult.Done(_invoice.Id));
        discrepancy.Should().BeEquivalentTo(new
        {
            Status = DiscrepancyStatus.Resolved,
            ResolutionNote = "Short-shipped 8 tonnes; credit note CN-221 agreed.",
            ResolvedBy = Marcus,
            ResolvedAt = Now,
        });
        _invoice.Status.Should().Be(InvoiceStatus.Released);
        _invoice.ReleasedBy.Should().Be(Marcus);
        _settlement.Lines.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { InvoiceId = _invoice.Id, Amount = 288_000.00m, Quantity = 400m, Currency = "CAD" });
        _settlement.Audit.Select(a => a.Action).Should().Equal(
            AuditActions.DeliveryRealized, AuditActions.InvoiceHeld, AuditActions.DiscrepancyResolved, AuditActions.InvoiceReleased);
        _settlement.Audit[2].Detail.Should().Be("QuantityMismatch on INV-8841 resolved: Short-shipped 8 tonnes; credit note CN-221 agreed.");
        _settlement.Audit[3].Detail.Should().Be("INV-8841 released for CAD 288000.00.");
        _ledger.Single(_invoice.DocumentId).Status.Should().Be(LedgerStatus.Completed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Resolving_without_a_note_is_rejected(string? note)
    {
        var ct = TestContext.Current.CancellationToken;
        await Realize.HandleAsync(_delivery.Id, 392m, null, Sofia, ct);

        var result = await Resolve.HandleAsync(_invoice.Discrepancies.Single().Id, note, Marcus, ct);

        result.Outcome.Should().Be(DeskOutcome.Rejected);
        _invoice.HasOpenDiscrepancies.Should().BeTrue();
        _settlement.Audit.Should().HaveCount(2, "nothing is audited for a rejected request");
    }

    [Fact]
    public async Task Unknown_ids_are_not_found_and_a_second_release_is_rejected()
    {
        var ct = TestContext.Current.CancellationToken;

        (await Resolve.HandleAsync(Guid.NewGuid(), "Note.", Marcus, ct)).Outcome.Should().Be(DeskOutcome.NotFound);
        (await Release.HandleAsync(Guid.NewGuid(), Marcus, ct)).Outcome.Should().Be(DeskOutcome.NotFound);

        (await Release.HandleAsync(_invoice.Id, Marcus, ct)).Outcome.Should().Be(DeskOutcome.Done, "a matched invoice needs no resolution");
        (await Release.HandleAsync(_invoice.Id, Marcus, ct)).Outcome.Should().Be(DeskOutcome.Rejected);
        _settlement.Lines.Should().ContainSingle();
    }
}
