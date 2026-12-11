namespace SettleDesk.Testing;

/// <summary>The text of the sample documents, as the PDF reader returns it.</summary>
public static class SampleText
{
    public const string CommercialInvoice = """
        COMMERCIAL INVOICE
        Invoice No: INV-8841
        Contract Ref: CTR-1042
        Seller: Wascana Plains Grain Co-operative
        Buyer: Harbour and Grain Terminals Ltd.
        Broker: Northshore Grain Brokerage
        Invoice Date: 2026-10-22
        Incoterm: CPT Vancouver
        Port of Loading: Moose Jaw
        Port of Discharge: Vancouver
        Description of Goods: Canola, No. 1 Canada
        Quantity: 400 tonnes
        Unit Price: CAD 720.00
        Grade: No. 1 Canada
        Dockage Allowance: 1.0 percent
        Total Amount: CAD 288,000.00
        Payment Terms: Net 30 days from invoice date
        SettleDesk sample document. All data is invented.
        """;

    public const string BillOfLading = """
        BILL OF LADING
        Document No: BL-20417
        Contract Ref: CTR-1042
        Shipper: Wascana Plains Grain Co-operative
        Consignee: Harbour and Grain Terminals Ltd.
        Notify Party: Northshore Grain Brokerage
        Carrier: Bluewater Rail Logistics
        Train: QPR 418 West, 4 covered hopper cars
        Port of Loading: Moose Jaw
        Port of Discharge: Vancouver
        Shipped on Board: 2026-10-21
        Description of Goods: Canola, No. 1 Canada
        Quantity: 400 tonnes
        Gross Weight: 526,000.00 kg
        Net Weight: 400,000.00 kg
        Freight: Prepaid
        """;

    public const string PackingList = """
        PACKING LIST
        Packing List No: PL-5530
        Contract Ref: CTR-1042
        Shipper: Wascana Plains Grain Co-operative
        Consignee: Harbour and Grain Terminals Ltd.
        Packing Date: 2026-10-20
        Port of Loading: Moose Jaw
        Port of Discharge: Vancouver
        Description of Goods: Canola, No. 1 Canada
        Quantity: 400 tonnes
        Packaging: Bulk in 4 covered hopper cars
        Gross Weight: 526,000.00 kg
        Net Weight: 400,000.00 kg
        Marks and Numbers: QPRX 418201 to 418204
        """;
}
