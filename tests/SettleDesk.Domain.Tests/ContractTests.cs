using SettleDesk.Domain.Common;
using SettleDesk.Domain.Contracts;

namespace SettleDesk.Domain.Tests;

public class ContractTests
{
    private static readonly Guid Seller = Guid.NewGuid();
    private static readonly Guid Buyer = Guid.NewGuid();

    private static Contract Create(
        string reference = "ctr-1042",
        decimal quantity = 400m,
        decimal unitPrice = 120.625m,
        string currency = "cad",
        Guid? seller = null,
        Guid? buyer = null) =>
        new(Guid.NewGuid(), reference, "Green coffee", quantity, "bag", unitPrice, currency, "cif",
            seller ?? Seller, buyer ?? Buyer, new DateOnly(2026, 9, 14));

    [Fact]
    public void Ctr1042_is_worth_48250_cad()
    {
        var contract = Create();

        contract.TotalValue.Should().Be(48_250.00m);
        contract.Reference.Should().Be("CTR-1042");
        contract.Currency.Should().Be("CAD");
        contract.Incoterm.Should().Be("CIF");
    }

    [Fact]
    public void Total_value_is_rounded_to_cents()
    {
        Create(quantity: 3m, unitPrice: 0.3333m).TotalValue.Should().Be(1.00m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantity_must_be_positive(decimal quantity)
    {
        var act = () => Create(quantity: quantity);

        act.Should().Throw<DomainException>().WithMessage("Quantity*");
    }

    [Fact]
    public void Unit_price_must_be_positive()
    {
        var act = () => Create(unitPrice: 0m);

        act.Should().Throw<DomainException>().WithMessage("UnitPrice*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Reference_is_required(string reference)
    {
        var act = () => Create(reference: reference);

        act.Should().Throw<DomainException>().WithMessage("Reference is required.");
    }

    [Fact]
    public void Reference_has_a_maximum_length()
    {
        var act = () => Create(reference: new string('X', Contract.ReferenceMaxLength + 1));

        act.Should().Throw<DomainException>().WithMessage("*at most*");
    }

    [Theory]
    [InlineData("CA")]
    [InlineData("CADX")]
    public void Currency_must_be_three_letters(string currency)
    {
        var act = () => Create(currency: currency);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Seller_and_buyer_must_differ()
    {
        var act = () => Create(seller: Seller, buyer: Seller);

        act.Should().Throw<DomainException>().WithMessage("Seller and buyer*");
    }

    [Fact]
    public void Ids_are_required()
    {
        var act = () => Create(seller: Guid.Empty);

        act.Should().Throw<DomainException>().WithMessage("SellerId is required.");
    }
}
