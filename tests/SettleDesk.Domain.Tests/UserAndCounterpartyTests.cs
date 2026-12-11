using SettleDesk.Domain.Common;
using SettleDesk.Domain.Counterparties;
using SettleDesk.Domain.Users;

namespace SettleDesk.Domain.Tests;

public class UserAndCounterpartyTests
{
    [Fact]
    public void Email_is_stored_trimmed_and_lower_case()
    {
        var user = new User(Guid.NewGuid(), "  Marcus@SettleDesk.test ", "Marcus Bell", UserRole.Analyst, "hash", null);

        user.Email.Should().Be("marcus@settledesk.test");
        user.IsActive.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public void Email_must_look_like_an_email(string email)
    {
        var act = () => new User(Guid.NewGuid(), email, "Someone", UserRole.Broker, "hash", null);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Role_must_be_defined()
    {
        var act = () => new User(Guid.NewGuid(), "a@b.test", "Someone", (UserRole)99, "hash", null);

        act.Should().Throw<DomainException>().WithMessage("*role*");
    }

    [Fact]
    public void Counterparty_id_cannot_be_the_empty_guid()
    {
        var act = () => new User(Guid.NewGuid(), "a@b.test", "Someone", UserRole.Broker, "hash", Guid.Empty);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void A_user_can_be_deactivated()
    {
        var user = new User(Guid.NewGuid(), "a@b.test", "Someone", UserRole.Broker, "hash", Guid.NewGuid());

        user.Deactivate();

        user.IsActive.Should().BeFalse();
    }

    [Fact]
    public void Counterparty_country_is_upper_cased()
    {
        var counterparty = new Counterparty(Guid.NewGuid(), "Northshore Grain Brokerage", CounterpartyType.Broker, "ca");

        counterparty.Country.Should().Be("CA");
        counterparty.Name.Should().Be("Northshore Grain Brokerage");
    }

    [Theory]
    [InlineData("C")]
    [InlineData("CAN")]
    public void Counterparty_country_must_be_two_letters(string country)
    {
        var act = () => new Counterparty(Guid.NewGuid(), "Northshore Grain Brokerage", CounterpartyType.Broker, country);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Counterparty_type_must_be_defined()
    {
        var act = () => new Counterparty(Guid.NewGuid(), "Northshore Grain Brokerage", (CounterpartyType)0, "CA");

        act.Should().Throw<DomainException>();
    }
}
