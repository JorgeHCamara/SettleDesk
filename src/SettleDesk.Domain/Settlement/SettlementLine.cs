using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Settlement;

/// <summary>What is settled for a released invoice: the invoiced quantity and amount against a contract and delivery.</summary>
public sealed class SettlementLine
{
    private SettlementLine()
    {
        Currency = null!;
    }

    public SettlementLine(Guid id, Invoice invoice, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.Status != InvoiceStatus.Released)
        {
            throw new DomainException("A settlement line is written for a released invoice only.");
        }

        Id = Guard.NotEmpty(id, nameof(Id));
        InvoiceId = invoice.Id;
        ContractId = invoice.ContractId;
        DeliveryId = invoice.DeliveryId;
        Quantity = invoice.Quantity;
        Amount = invoice.Amount;
        Currency = invoice.Currency;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid InvoiceId { get; private set; }

    public Guid? ContractId { get; private set; }

    public Guid? DeliveryId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
