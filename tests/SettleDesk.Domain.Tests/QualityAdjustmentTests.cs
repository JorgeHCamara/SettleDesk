using SettleDesk.Domain.Common;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Domain.Tests;

/// <summary>
/// Grade and dockage: CTR-1042 is No. 1 Canada canola at CAD 720.00 per tonne with a dockage
/// allowance of 1.0 percent. The headline case is 2.5 percent dockage at unload.
/// </summary>
public class QualityAdjustmentTests
{
    private static readonly MatchingPolicy Policy = new();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 13, 0, 0, TimeSpan.Zero);

    private static Contract Ctr1042(string? grade = "No. 1 Canada", decimal? allowance = 1.0m) =>
        new(Guid.NewGuid(), "CTR-1042", "Canola, No. 1 Canada", 400m, "tonne", 720.00m, "CAD", "CPT", Guid.NewGuid(), Guid.NewGuid(),
            new DateOnly(2026, 9, 14), grade, allowance);

    private static Delivery Unloaded(Contract contract, string? grade, decimal? dockage, decimal quantity = 400m)
    {
        var delivery = new Delivery(Guid.NewGuid(), contract.Id, 400m, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, 18));
        delivery.Realize(quantity, new DateOnly(2026, 11, 20), grade, dockage);
        return delivery;
    }

    private static InvoiceFacts Inv8841 =>
        new("INV-8841", "CTR-1042", "Wascana Plains Grain Co-operative", "Canola, No. 1 Canada", 400m, 288_000.00m, "CAD", new DateOnly(2026, 10, 22));

    [Fact]
    public void Dockage_of_2_5_percent_against_an_allowance_of_1_0_takes_10_80_off_each_tonne()
    {
        var contract = Ctr1042();

        var finding = InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 1 Canada", 2.5m), Policy)
            .Should().ContainSingle("quantity and amount agree; only the dockage is over").Subject;

        finding.Type.Should().Be(DiscrepancyType.QualityAdjustment);
        finding.PriceAdjustmentPerUnit.Should().Be(-10.80m, "1.5 points over the allowance at CAD 720.00 per tonne");
        finding.Expected.Should().Be("dockage up to 1 %");
        finding.Actual.Should().Be("dockage 2.5 %");
        finding.Detail.Should().Be(
            "The delivery for CTR-1042 unloaded with 2.5 % dockage; the contract allows 1 %. "
            + "The 1.5 points above the allowance change the price by CAD -10.80 per tonne, "
            + "CAD -4,320.00 on the 400 tonne of invoice INV-8841.");
    }

    [Theory]
    [InlineData(720.00, 1.0, 2.5, -10.80)]
    [InlineData(720.00, 1.0, 1.0, 0)]
    [InlineData(720.00, 1.0, 0.4, 0)]
    [InlineData(720.00, 0, 0.5, -3.60)]
    [InlineData(312.50, 1.5, 2.0, -1.56)] // 1.5625 rounds to even
    [InlineData(100.00, 1.0, 100, -99.00)]
    public void The_adjustment_is_the_share_of_the_price_above_the_allowance(
        decimal unitPrice, decimal allowance, decimal dockage, decimal expected) =>
        InvoiceMatcher.DockageAdjustmentPerUnit(unitPrice, allowance, dockage).Should().Be(expected);

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.99)]
    [InlineData(0)]
    public void Dockage_at_or_under_the_allowance_is_no_finding(decimal dockage)
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 1 Canada", dockage), Policy).Should().BeEmpty();
    }

    [Fact]
    public void The_allowance_has_no_tolerance_on_top()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 1 Canada", 1.01m), new MatchingPolicy { TolerancePercent = 5m })
            .Should().ContainSingle().Which.PriceAdjustmentPerUnit.Should().Be(-0.07m);
    }

    [Fact]
    public void A_lower_grade_is_a_quality_adjustment_without_an_amount()
    {
        var contract = Ctr1042();

        var finding = InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 2 Canada", 1.0m), Policy).Should().ContainSingle().Subject;

        finding.Type.Should().Be(DiscrepancyType.QualityAdjustment);
        finding.PriceAdjustmentPerUnit.Should().BeNull("the contract sets no price for another grade");
        finding.Expected.Should().Be("grade No. 1 Canada");
        finding.Actual.Should().Be("grade No. 2 Canada");
        finding.Detail.Should().Be("It graded No. 2 Canada; contract CTR-1042 is for No. 1 Canada and sets no price for another grade.");
    }

    [Fact]
    public void The_grade_is_compared_without_case_or_punctuation()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "no 1 canada", 0.8m), Policy).Should().BeEmpty();
    }

    [Fact]
    public void Excess_dockage_and_a_lower_grade_are_one_finding()
    {
        var contract = Ctr1042();

        var finding = InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 2 Canada", 2.5m), Policy).Should().ContainSingle().Subject;

        finding.PriceAdjustmentPerUnit.Should().Be(-10.80m);
        finding.Expected.Should().Be("dockage up to 1 %, grade No. 1 Canada");
        finding.Actual.Should().Be("dockage 2.5 %, grade No. 2 Canada");
        finding.Detail.Length.Should().BeLessThanOrEqualTo(Discrepancy.DetailMaxLength);
    }

    [Fact]
    public void A_short_delivery_with_excess_dockage_raises_both_scenarios()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841, contract, Unloaded(contract, "No. 1 Canada", 2.5m, quantity: 392m), Policy)
            .Select(f => f.Type).Should().Equal(DiscrepancyType.QuantityMismatch, DiscrepancyType.QualityAdjustment);
    }

    [Fact]
    public void Nothing_is_raised_when_the_contract_has_no_quality_terms_or_the_unload_was_not_assessed()
    {
        var plain = Ctr1042(grade: null, allowance: null);
        var withTerms = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841, plain, Unloaded(plain, "Sample grade", 9m), Policy).Should().BeEmpty();
        InvoiceMatcher.Evaluate(Inv8841, withTerms, Unloaded(withTerms, null, null), Policy).Should().BeEmpty();
        InvoiceMatcher.Evaluate(Inv8841, withTerms, delivery: null, Policy).Should().BeEmpty();
    }

    [Fact]
    public void The_dockage_discrepancy_holds_the_invoice_until_the_analyst_resolves_and_releases_it()
    {
        var contract = Ctr1042();
        var delivery = Unloaded(contract, "No. 1 Canada", 2.5m);
        var invoice = new Invoice(
            Guid.NewGuid(), "INV-8841", "Wascana Plains Grain Co-operative", contract.SellerId, contract.Id, delivery.Id,
            Guid.NewGuid(), Guid.NewGuid(), 288_000.00m, "CAD", 400m, "tonne", Now);

        invoice.ApplyFindings(InvoiceMatcher.Evaluate(Inv8841, contract, delivery, Policy), Now);

        invoice.Status.Should().Be(InvoiceStatus.Held);
        var discrepancy = invoice.Discrepancies.Should().ContainSingle().Subject;
        discrepancy.Type.Should().Be(DiscrepancyType.QualityAdjustment);
        discrepancy.PriceAdjustmentPerUnit.Should().Be(-10.80m);
        var release = () => invoice.Release("marcus@settledesk.test", Now);
        release.Should().Throw<DomainException>();

        invoice.ResolveDiscrepancy(discrepancy.Id, "Credit note CN-305 for CAD 4,320.00 agreed with Wascana Plains.", "marcus@settledesk.test", Now);
        invoice.Release("marcus@settledesk.test", Now);

        invoice.Status.Should().Be(InvoiceStatus.Released);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(100.1)]
    public void Dockage_and_the_allowance_are_percentages(decimal percent)
    {
        var contract = Ctr1042();
        var delivery = new Delivery(Guid.NewGuid(), contract.Id, 400m, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, 18));

        var realize = () => delivery.Realize(400m, new DateOnly(2026, 11, 20), "No. 1 Canada", percent);
        var create = () => Ctr1042(allowance: percent);

        realize.Should().Throw<DomainException>();
        delivery.Status.Should().Be(DeliveryStatus.Pending, "a refused realization changes nothing");
        create.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_blank_grade_is_no_grade()
    {
        var contract = Ctr1042(grade: "  ");
        var delivery = Unloaded(contract, " ", 0.5m);

        contract.Grade.Should().BeNull();
        delivery.RealizedGrade.Should().BeNull();
        delivery.RealizedDockagePercent.Should().Be(0.5m);
    }
}
