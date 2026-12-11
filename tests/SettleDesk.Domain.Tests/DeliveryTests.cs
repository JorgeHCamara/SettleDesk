using SettleDesk.Domain.Common;
using SettleDesk.Domain.Deliveries;

namespace SettleDesk.Domain.Tests;

public class DeliveryTests
{
    private static Delivery Create(decimal planned = 400m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), planned, "Moose Jaw", "Vancouver", new DateOnly(2026, 11, 18));

    [Fact]
    public void A_new_delivery_is_pending()
    {
        var delivery = Create();

        delivery.Status.Should().Be(DeliveryStatus.Pending);
        delivery.RealizedQuantity.Should().BeNull();
        delivery.RealizedOn.Should().BeNull();
    }

    [Fact]
    public void Realizing_records_what_arrived()
    {
        var delivery = Create();

        delivery.Realize(392m, new DateOnly(2026, 11, 20));

        delivery.Status.Should().Be(DeliveryStatus.Realized);
        delivery.RealizedQuantity.Should().Be(392m);
        delivery.RealizedOn.Should().Be(new DateOnly(2026, 11, 20));
        delivery.PlannedQuantity.Should().Be(400m);
    }

    [Fact]
    public void A_delivery_can_be_realized_only_once()
    {
        var delivery = Create();
        delivery.Realize(392m, new DateOnly(2026, 11, 20));

        var act = () => delivery.Realize(400m, new DateOnly(2026, 11, 21));

        act.Should().Throw<DomainException>().WithMessage("*already realized*");
    }

    [Fact]
    public void Nothing_arriving_is_a_valid_realization()
    {
        var delivery = Create();

        delivery.Realize(0m, new DateOnly(2026, 11, 20));

        delivery.RealizedQuantity.Should().Be(0m);
    }

    [Fact]
    public void Realized_quantity_cannot_be_negative()
    {
        var act = () => Create().Realize(-1m, new DateOnly(2026, 11, 20));

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Planned_quantity_must_be_positive()
    {
        var act = () => Create(planned: 0m);

        act.Should().Throw<DomainException>().WithMessage("PlannedQuantity*");
    }

    [Fact]
    public void Ports_are_required()
    {
        var act = () => new Delivery(Guid.NewGuid(), Guid.NewGuid(), 1m, " ", "Vancouver", new DateOnly(2026, 1, 1));

        act.Should().Throw<DomainException>().WithMessage("OriginPort is required.");
    }
}
