using SettleDesk.Domain.Common;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Domain.Tests;

public class InvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid WascanaPlains = Guid.NewGuid();

    private static readonly MatchFinding Quantity =
        new(DiscrepancyType.QuantityMismatch, "392 tonne", "400 tonne", "Invoice INV-8841 bills 400 tonne; the realized delivery for CTR-1042 is 392.");

    private static readonly MatchFinding Amount =
        new(DiscrepancyType.AmountMismatch, "CAD 288,000.00", "CAD 50,000.00", "Invoice INV-8841 totals CAD 50,000.00.");

    private static Invoice Inv8841(Guid? issuer = null, string issuerName = "Wascana Plains Grain Co-operative") =>
        new(Guid.NewGuid(), " inv-8841 ", issuerName, issuer, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            288_000.00m, "cad", 400m, "tonne", Now);

    [Fact]
    public void A_new_invoice_is_a_draft_with_a_normalized_reference()
    {
        var invoice = Inv8841(WascanaPlains);

        invoice.Status.Should().Be(InvoiceStatus.Draft);
        invoice.Reference.Should().Be("INV-8841");
        invoice.Currency.Should().Be("CAD");
        invoice.IssuerKey.Should().Be(WascanaPlains.ToString("D"));
    }

    [Fact]
    public void The_issuer_key_falls_back_to_the_normalized_name()
    {
        Inv8841(issuer: null, "Wascana Plains Grain Co-operative.").IssuerKey.Should().Be("name:WASCANAPLAINSGRAINCOOPERATIVE");
        Invoice.BuildIssuerKey(null, "  wascana  plains grain CO-OPERATIVE ").Should().Be("name:WASCANAPLAINSGRAINCOOPERATIVE");
        Invoice.BuildIssuerKey(null, null).Should().Be("name:UNKNOWN");
    }

    [Fact]
    public void No_findings_make_the_invoice_matched()
    {
        var invoice = Inv8841();

        invoice.ApplyFindings([], Now).Should().BeEmpty();

        invoice.Status.Should().Be(InvoiceStatus.Matched);
    }

    [Fact]
    public void Findings_hold_the_invoice_with_one_open_discrepancy_each()
    {
        var invoice = Inv8841();

        var added = invoice.ApplyFindings([Quantity, Amount], Now);

        invoice.Status.Should().Be(InvoiceStatus.Held);
        added.Should().HaveCount(2).And.OnlyContain(d => d.Status == DiscrepancyStatus.Open && d.InvoiceId == invoice.Id && d.RaisedAt == Now);
        invoice.Discrepancies.Select(d => d.Type).Should().Equal(DiscrepancyType.QuantityMismatch, DiscrepancyType.AmountMismatch);
    }

    [Fact]
    public void A_finding_that_is_already_open_is_not_raised_twice()
    {
        var invoice = Inv8841();
        invoice.ApplyFindings([Quantity], Now);

        invoice.ApplyFindings([Quantity, Amount], Now.AddMinutes(1)).Should().ContainSingle().Which.Type.Should().Be(DiscrepancyType.AmountMismatch);

        invoice.Discrepancies.Should().HaveCount(2);
    }

    [Fact]
    public void A_matched_invoice_becomes_held_when_a_later_comparison_finds_a_difference()
    {
        var invoice = Inv8841();
        invoice.ApplyFindings([], Now);

        invoice.ApplyFindings([Quantity], Now.AddDays(1));

        invoice.Status.Should().Be(InvoiceStatus.Held);
    }

    [Fact]
    public void Resolving_needs_a_note_and_keeps_who_and_when()
    {
        var invoice = Inv8841();
        var discrepancy = invoice.ApplyFindings([Quantity], Now).Single();

        var blank = () => invoice.ResolveDiscrepancy(discrepancy.Id, "   ", "marcus@settledesk.test", Now);
        blank.Should().Throw<DomainException>();

        invoice.ResolveDiscrepancy(discrepancy.Id, " Short-shipped 8 tonnes; credit note CN-221 agreed. ", "marcus@settledesk.test", Now.AddHours(1));

        discrepancy.Status.Should().Be(DiscrepancyStatus.Resolved);
        discrepancy.ResolutionNote.Should().Be("Short-shipped 8 tonnes; credit note CN-221 agreed.");
        discrepancy.ResolvedBy.Should().Be("marcus@settledesk.test");
        discrepancy.ResolvedAt.Should().Be(Now.AddHours(1));
        invoice.Status.Should().Be(InvoiceStatus.Held, "resolving does not release");
        invoice.HasOpenDiscrepancies.Should().BeFalse();
    }

    [Fact]
    public void A_discrepancy_is_resolved_once_and_only_on_its_own_invoice()
    {
        var invoice = Inv8841();
        var discrepancy = invoice.ApplyFindings([Quantity], Now).Single();
        invoice.ResolveDiscrepancy(discrepancy.Id, "Agreed.", "marcus@settledesk.test", Now);

        var again = () => invoice.ResolveDiscrepancy(discrepancy.Id, "Again.", "marcus@settledesk.test", Now);
        var foreign = () => Inv8841().ResolveDiscrepancy(discrepancy.Id, "Agreed.", "marcus@settledesk.test", Now);

        again.Should().Throw<DomainException>().WithMessage("*already resolved*");
        foreign.Should().Throw<DomainException>().WithMessage("*does not belong*");
    }

    [Fact]
    public void A_held_invoice_is_released_only_after_every_discrepancy_is_resolved()
    {
        var invoice = Inv8841();
        var discrepancies = invoice.ApplyFindings([Quantity, Amount], Now);
        var release = () => invoice.Release("marcus@settledesk.test", Now.AddHours(2));

        release.Should().Throw<DomainException>().WithMessage("Resolve every discrepancy*");
        invoice.ResolveDiscrepancy(discrepancies[0].Id, "Agreed.", "marcus@settledesk.test", Now);
        release.Should().Throw<DomainException>();
        invoice.ResolveDiscrepancy(discrepancies[1].Id, "Agreed.", "marcus@settledesk.test", Now);
        release();

        invoice.Status.Should().Be(InvoiceStatus.Released);
        invoice.ReleasedBy.Should().Be("marcus@settledesk.test");
        invoice.ReleasedAt.Should().Be(Now.AddHours(2));
    }

    [Fact]
    public void A_draft_cannot_be_released_and_a_released_invoice_is_final()
    {
        var draft = Inv8841();
        var releaseDraft = () => draft.Release("marcus@settledesk.test", Now);
        releaseDraft.Should().Throw<DomainException>().WithMessage("*not been matched*");

        var invoice = Inv8841();
        invoice.ApplyFindings([], Now);
        invoice.Release("marcus@settledesk.test", Now);

        var releaseAgain = () => invoice.Release("marcus@settledesk.test", Now);
        var matchAgain = () => invoice.ApplyFindings([Quantity], Now);
        releaseAgain.Should().Throw<DomainException>().WithMessage("*already released*");
        matchAgain.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_settlement_line_copies_the_released_invoice()
    {
        var invoice = Inv8841();
        invoice.ApplyFindings([], Now);
        var unreleased = () => new SettlementLine(Guid.NewGuid(), invoice, Now);
        unreleased.Should().Throw<DomainException>();

        invoice.Release("marcus@settledesk.test", Now);
        var line = new SettlementLine(Guid.NewGuid(), invoice, Now);

        line.Should().BeEquivalentTo(new
        {
            InvoiceId = invoice.Id,
            invoice.ContractId,
            invoice.DeliveryId,
            Quantity = 400m,
            Amount = 288_000.00m,
            Currency = "CAD",
        });
    }

    [Theory]
    [InlineData("", "CAD")]
    [InlineData("INV-1", "CA")]
    public void Invalid_invoices_are_refused(string reference, string currency)
    {
        var act = () => new Invoice(Guid.NewGuid(), reference, "Seller", null, null, null, Guid.NewGuid(), Guid.NewGuid(), 1m, currency, 1m, "tonne", Now);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void An_invoice_without_currency_or_unit_is_kept_for_the_analyst()
    {
        var invoice = new Invoice(Guid.NewGuid(), "INV-1", string.Empty, null, null, null, Guid.NewGuid(), Guid.NewGuid(), 0m, null, 0m, null, Now);

        invoice.Currency.Should().Be(Invoice.UnknownCurrency);
    }
}
