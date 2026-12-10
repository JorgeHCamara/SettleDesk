namespace SettleDesk.Testing;

/// <summary>The text of the sample documents, as the PDF reader returns it.</summary>
public static class SampleText
{
    public const string CommercialInvoice = """
        COMMERCIAL INVOICE
        Invoice No: INV-8841
        Contract Ref: CTR-1042
        Seller: Santos Coffee Exporters Ltda
        Buyer: Harbour and Grain Co.
        Broker: Northshore Brokerage
        Invoice Date: 2026-10-22
        Incoterm: CIF Halifax
        Port of Loading: Santos
        Port of Discharge: Halifax
        Description of Goods: Green coffee, Santos NY 2/3
        Quantity: 400 bags
        Unit Price: CAD 120.625
        Total Amount: CAD 48,250.00
        Payment Terms: Net 30 days from invoice date
        SettleDesk sample document. All data is invented.
        """;

    public const string BillOfLading = """
        BILL OF LADING
        Document No: BL-20417
        Contract Ref: CTR-1042
        Shipper: Santos Coffee Exporters Ltda
        Consignee: Harbour and Grain Co.
        Notify Party: Northshore Brokerage
        Carrier: Bluewater Forwarding
        Vessel: MV Atlantic Meridian, voyage 118N
        Port of Loading: Santos
        Port of Discharge: Halifax
        Shipped on Board: 2026-10-21
        Description of Goods: Green coffee, Santos NY 2/3
        Quantity: 400 bags
        Gross Weight: 24,280.00 kg
        Net Weight: 24,000.00 kg
        Freight: Prepaid
        """;

    public const string PackingList = """
        PACKING LIST
        Packing List No: PL-5530
        Contract Ref: CTR-1042
        Shipper: Santos Coffee Exporters Ltda
        Consignee: Harbour and Grain Co.
        Packing Date: 2026-10-20
        Port of Loading: Santos
        Port of Discharge: Halifax
        Description of Goods: Green coffee, Santos NY 2/3
        Quantity: 400 bags
        Packaging: 60 kg jute bags on 20 pallets
        Gross Weight: 24,280.00 kg
        Net Weight: 24,000.00 kg
        Marks and Numbers: HGC / CTR-1042 / 1-400
        """;
}
