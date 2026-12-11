using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Domain.Tests;

public class MatchingTests
{
    private static readonly Guid Seller = Guid.NewGuid();
    private static readonly MatchingPolicy Policy = new();

    private static Contract Ctr1042(string reference = "CTR-1042", string commodity = "Canola", DateOnly? date = null) =>
        new(Guid.NewGuid(), reference, commodity, 400m, "tonne", 720.00m, "CAD", "CPT", Seller, Guid.NewGuid(),
            date ?? new DateOnly(2026, 9, 14));

    private static Delivery DeliveryOf(Contract contract, decimal planned = 400m, decimal? realized = null, int arrivalDay = 18)
    {
        var delivery = new Delivery(Guid.NewGuid(), contract.Id, planned, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, arrivalDay));
        if (realized is { } quantity)
        {
            delivery.Realize(quantity, new DateOnly(2026, 11, 20));
        }

        return delivery;
    }

    private static InvoiceFacts Inv8841(
        decimal quantity = 400m, decimal? amount = 288_000.00m, string? currency = "CAD", string? contractReference = "CTR-1042") =>
        new("INV-8841", contractReference, "Wascana Plains Grain Co-operative", "Canola", quantity, amount, currency, new DateOnly(2026, 10, 22));

    // ---- Tolerance: properties over seeded random values ----

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 25)];

    private static (decimal Expected, decimal Percent) Draw(int seed)
    {
        var random = new Random(seed);
        var expected = random.Next(1, 5_000_000) / 100m; // 0.01 to 50,000.00
        var percent = random.Next(0, 5_000) / 1000m;     // 0 to 4.999 percent
        return (expected, percent);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void The_edge_of_the_tolerance_is_inside_and_one_step_beyond_is_outside(int seed)
    {
        var (expected, percent) = Draw(seed);
        var allowed = expected * percent / 100m; // exact in decimal
        const decimal Step = 0.0000000001m;

        Tolerance.IsWithin(expected, expected + allowed, percent).Should().BeTrue("the upper edge is inside");
        Tolerance.IsWithin(expected, expected - allowed, percent).Should().BeTrue("the lower edge is inside");
        Tolerance.IsWithin(expected, expected + allowed + Step, percent).Should().BeFalse("just above the upper edge");
        Tolerance.IsWithin(expected, expected - allowed - Step, percent).Should().BeFalse("just below the lower edge");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Tolerance_is_symmetric_and_grows_with_the_percentage(int seed)
    {
        var (expected, percent) = Draw(seed);
        var random = new Random(seed * 7919);
        for (var i = 0; i < 40; i++)
        {
            var difference = random.Next(0, 300_000) / 1000m;
            var above = Tolerance.IsWithin(expected, expected + difference, percent);

            Tolerance.IsWithin(expected, expected - difference, percent).Should().Be(above, "over and under by the same amount are treated alike");
            Tolerance.IsWithin(-expected, -expected - difference, percent).Should().Be(above, "the sign of the expected value does not matter");
            if (above)
            {
                Tolerance.IsWithin(expected, expected + difference, percent + 0.25m).Should().BeTrue("a wider tolerance accepts whatever a narrower one does");
                Tolerance.IsWithin(expected, expected + (difference / 2), percent).Should().BeTrue("a smaller difference is accepted too");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Zero_tolerance_accepts_only_the_exact_value(int seed)
    {
        var (expected, _) = Draw(seed);

        Tolerance.IsWithin(expected, expected, 0m).Should().BeTrue();
        Tolerance.IsWithin(expected, expected + 0.0001m, 0m).Should().BeFalse();
        Tolerance.IsWithin(expected, expected - 0.0001m, 0m).Should().BeFalse();
    }

    [Fact]
    public void Nothing_but_zero_is_within_tolerance_of_zero()
    {
        Tolerance.IsWithin(0m, 0m, 0.5m).Should().BeTrue();
        Tolerance.IsWithin(0m, 0.01m, 99m).Should().BeFalse();
    }

    [Fact]
    public void A_negative_tolerance_is_refused()
    {
        var act = () => Tolerance.IsWithin(100m, 100m, -0.1m);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ---- The matcher at the default 0.5 percent ----

    [Theory]
    [InlineData(400, true)]
    [InlineData(398, true)]      // exactly 0.5 percent under
    [InlineData(397.99, false)]
    [InlineData(402, true)]      // exactly 0.5 percent over
    [InlineData(402.01, false)]
    [InlineData(392, false)]
    public void Quantity_is_compared_with_the_delivery_at_half_a_percent(decimal invoiced, bool matches)
    {
        var contract = Ctr1042();
        var invoice = Inv8841(quantity: invoiced, amount: Math.Round(invoiced * 720.00m, 2));

        var findings = InvoiceMatcher.Evaluate(invoice, contract, DeliveryOf(contract), Policy);

        findings.Select(f => f.Type).Should().BeEquivalentTo(matches ? [] : new[] { DiscrepancyType.QuantityMismatch });
    }

    [Theory]
    [InlineData(288000.00, true)]
    [InlineData(286560.00, true)]   // exactly 0.5 percent under
    [InlineData(286559.99, false)]
    [InlineData(289440.00, true)]   // exactly 0.5 percent over
    [InlineData(289440.01, false)]
    public void Amount_is_compared_with_quantity_at_the_contract_price_at_half_a_percent(decimal amount, bool matches)
    {
        var contract = Ctr1042();

        var findings = InvoiceMatcher.Evaluate(Inv8841(amount: amount), contract, DeliveryOf(contract), Policy);

        findings.Select(f => f.Type).Should().BeEquivalentTo(matches ? [] : new[] { DiscrepancyType.AmountMismatch });
    }

    [Fact]
    public void The_tolerance_is_configurable()
    {
        var contract = Ctr1042();
        var invoice = Inv8841(quantity: 392m, amount: 392m * 720.00m);

        InvoiceMatcher.Evaluate(invoice, contract, DeliveryOf(contract), new MatchingPolicy { TolerancePercent = 2m })
            .Should().BeEmpty("392 is exactly 2 percent under 400");
        InvoiceMatcher.Evaluate(invoice, contract, DeliveryOf(contract), new MatchingPolicy { TolerancePercent = 1.99m })
            .Should().ContainSingle();
    }

    [Fact]
    public void An_invoice_for_400_tonnes_matches_the_planned_delivery_and_is_held_once_392_are_realized()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841(), contract, DeliveryOf(contract), Policy).Should().BeEmpty();

        var finding = InvoiceMatcher.Evaluate(Inv8841(), contract, DeliveryOf(contract, realized: 392m), Policy)
            .Should().ContainSingle("the amount still agrees with the 400 tonnes billed").Subject;
        finding.Type.Should().Be(DiscrepancyType.QuantityMismatch);
        finding.Expected.Should().Be("392 tonne");
        finding.Actual.Should().Be("400 tonne");
        finding.Detail.Should().Be("Invoice INV-8841 bills 400 tonne; the realized delivery for CTR-1042 is 392.");
    }

    [Fact]
    public void Without_a_delivery_the_contract_quantity_is_the_reference()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841(quantity: 300m, amount: 300m * 720.00m), contract, delivery: null, Policy)
            .Should().ContainSingle().Which.Detail.Should().Contain("contract quantity");
    }

    [Fact]
    public void A_missing_contract_is_the_only_finding()
    {
        var finding = InvoiceMatcher.Evaluate(Inv8841(contractReference: "CTR-9999"), contract: null, delivery: null, Policy)
            .Should().ContainSingle().Subject;

        finding.Type.Should().Be(DiscrepancyType.MissingContract);
        finding.Actual.Should().Be("CTR-9999");
    }

    [Theory]
    [InlineData(null, "CAD")]
    [InlineData(288000.00, "USD")]
    [InlineData(288000.00, null)]
    public void A_missing_amount_or_another_currency_is_an_amount_mismatch(double? amount, string? currency)
    {
        var contract = Ctr1042();

        var findings = InvoiceMatcher.Evaluate(Inv8841(amount: (decimal?)amount, currency: currency), contract, DeliveryOf(contract), Policy);

        findings.Should().ContainSingle().Which.Type.Should().Be(DiscrepancyType.AmountMismatch);
    }

    [Fact]
    public void Quantity_and_amount_can_both_be_wrong()
    {
        var contract = Ctr1042();

        InvoiceMatcher.Evaluate(Inv8841(quantity: 380m), contract, DeliveryOf(contract), Policy).Select(f => f.Type)
            .Should().Equal(DiscrepancyType.QuantityMismatch, DiscrepancyType.AmountMismatch);
    }

    // ---- Contract resolution ----

    [Theory]
    [InlineData("CTR-1042")]
    [InlineData("ctr 1042")]
    [InlineData(" Ctr-1042 ")]
    public void A_contract_is_found_by_its_reference_however_it_is_typed(string reference)
    {
        var contract = Ctr1042();
        var candidates = new[] { new ContractCandidate(Ctr1042("CTR-1044"), "Someone Else"), new ContractCandidate(contract, "Wascana Plains Grain Co-operative") };

        ContractResolver.Resolve(Inv8841(contractReference: reference), candidates, Policy)!.Contract.Should().BeSameAs(contract);
    }

    [Fact]
    public void Without_a_usable_reference_the_seller_commodity_and_date_find_the_contract()
    {
        var contract = Ctr1042();
        var candidates = new[]
        {
            new ContractCandidate(contract, "WASCANA PLAINS GRAIN CO-OPERATIVE."),
            new ContractCandidate(Ctr1042("CTR-2001", commodity: "Cocoa beans"), "Wascana Plains Grain Co-operative"),
            new ContractCandidate(Ctr1042("CTR-2002"), "Another Seller"),
        };

        ContractResolver.Resolve(Inv8841(contractReference: "CTR-0000"), candidates, Policy)!.Contract.Should().BeSameAs(contract);
        ContractResolver.Resolve(Inv8841(contractReference: null), candidates, Policy)!.Contract.Should().BeSameAs(contract);
    }

    [Theory]
    [InlineData(120, true)]
    [InlineData(121, false)]
    [InlineData(-120, true)]
    [InlineData(-121, false)]
    public void The_date_window_is_inclusive(int daysFromInvoiceDate, bool found)
    {
        var contract = Ctr1042(date: new DateOnly(2026, 10, 22).AddDays(daysFromInvoiceDate));
        var candidates = new[] { new ContractCandidate(contract, "Wascana Plains Grain Co-operative") };

        (ContractResolver.Resolve(Inv8841(contractReference: null), candidates, Policy) is not null).Should().Be(found);
    }

    [Fact]
    public void Two_fitting_contracts_are_not_guessed_between()
    {
        var candidates = new[]
        {
            new ContractCandidate(Ctr1042("CTR-3001"), "Wascana Plains Grain Co-operative"),
            new ContractCandidate(Ctr1042("CTR-3002"), "Wascana Plains Grain Co-operative"),
        };

        ContractResolver.Resolve(Inv8841(contractReference: null), candidates, Policy).Should().BeNull();
    }

    // ---- Delivery selection ----

    [Fact]
    public void The_delivery_nearest_the_invoiced_quantity_is_chosen_and_the_earliest_wins_a_tie()
    {
        var contract = Ctr1042();
        var small = DeliveryOf(contract, planned: 150m, arrivalDay: 10);
        var large = DeliveryOf(contract, planned: 250m, arrivalDay: 20);
        var realized = DeliveryOf(contract, planned: 250m, realized: 180m, arrivalDay: 25);

        DeliverySelector.Select(240m, [small, large]).Should().BeSameAs(large);
        DeliverySelector.Select(200m, [large, small]).Should().BeSameAs(small, "both are 50 away; the earlier arrival wins");
        DeliverySelector.Select(185m, [small, large, realized]).Should().BeSameAs(realized, "a realized delivery counts with what arrived");
        DeliverySelector.Select(100m, []).Should().BeNull();
    }
}
