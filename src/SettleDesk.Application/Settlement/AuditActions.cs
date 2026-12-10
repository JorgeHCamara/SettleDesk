namespace SettleDesk.Application.Settlement;

public static class AuditActions
{
    public const string InvoiceMatched = "InvoiceMatched";
    public const string InvoiceHeld = "InvoiceHeld";
    public const string DeliveryRealized = "DeliveryRealized";
    public const string DiscrepancyResolved = "DiscrepancyResolved";
    public const string InvoiceReleased = "InvoiceReleased";

    public const string InvoiceEntity = "Invoice";
    public const string DeliveryEntity = "Delivery";
    public const string DiscrepancyEntity = "Discrepancy";
}
