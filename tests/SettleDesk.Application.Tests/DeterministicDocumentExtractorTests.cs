using NSubstitute;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class DeterministicDocumentExtractorTests
{
    [Fact]
    public void The_commercial_invoice_yields_INV_8841_for_CAD_48250_and_400_bags()
    {
        var invoice = DeterministicDocumentExtractor.Parse(SampleText.CommercialInvoice);

        invoice.DocumentType.Should().Be("CommercialInvoice");
        invoice.DocumentReference.Should().Be("INV-8841");
        invoice.ContractReference.Should().Be("CTR-1042");
        invoice.Parties.Seller.Should().Be("Santos Coffee Exporters Ltda");
        invoice.Parties.Buyer.Should().Be("Harbour and Grain Co.");
        invoice.Parties.Broker.Should().Be("Northshore Brokerage");
        invoice.Parties.Carrier.Should().BeNull();
        invoice.Commodity.Should().Be("Green coffee, Santos NY 2/3");
        invoice.Quantity.Should().Be(400m);
        invoice.QuantityUnit.Should().Be("bag");
        invoice.Currency.Should().Be("CAD");
        invoice.UnitPrice.Should().Be(120.625m);
        invoice.TotalAmount.Should().Be(48_250.00m);
        invoice.DocumentDate.Should().Be(new DateOnly(2026, 10, 22));
        invoice.PortOfLoading.Should().Be("Santos");
        invoice.PortOfDischarge.Should().Be("Halifax");
        invoice.GrossWeightKg.Should().BeNull();
    }

    [Fact]
    public void The_bill_of_lading_maps_shipper_consignee_and_notify_party()
    {
        var billOfLading = DeterministicDocumentExtractor.Parse(SampleText.BillOfLading);

        billOfLading.DocumentType.Should().Be("BillOfLading");
        billOfLading.DocumentReference.Should().Be("BL-20417");
        billOfLading.ContractReference.Should().Be("CTR-1042");
        billOfLading.Parties.Seller.Should().Be("Santos Coffee Exporters Ltda");
        billOfLading.Parties.Buyer.Should().Be("Harbour and Grain Co.");
        billOfLading.Parties.Broker.Should().Be("Northshore Brokerage");
        billOfLading.Parties.Carrier.Should().Be("Bluewater Forwarding");
        billOfLading.Quantity.Should().Be(400m);
        billOfLading.QuantityUnit.Should().Be("bag");
        billOfLading.GrossWeightKg.Should().Be(24_280.00m);
        billOfLading.NetWeightKg.Should().Be(24_000.00m);
        billOfLading.DocumentDate.Should().Be(new DateOnly(2026, 10, 21));
        billOfLading.Currency.Should().BeNull();
        billOfLading.TotalAmount.Should().BeNull();
    }

    [Fact]
    public void The_packing_list_yields_quantity_and_weights_without_money()
    {
        var packingList = DeterministicDocumentExtractor.Parse(SampleText.PackingList);

        packingList.DocumentType.Should().Be("PackingList");
        packingList.DocumentReference.Should().Be("PL-5530");
        packingList.ContractReference.Should().Be("CTR-1042");
        packingList.Parties.Broker.Should().BeNull("a packing list has no notify party");
        packingList.Quantity.Should().Be(400m);
        packingList.GrossWeightKg.Should().Be(24_280.00m);
        packingList.NetWeightKg.Should().Be(24_000.00m);
        packingList.DocumentDate.Should().Be(new DateOnly(2026, 10, 20));
        packingList.TotalAmount.Should().BeNull();
    }

    [Fact]
    public void Text_without_a_known_title_is_unreadable()
    {
        var parse = () => DeterministicDocumentExtractor.Parse("Quarterly newsletter\nQuantity: 400 bags");

        parse.Should().Throw<DocumentUnreadableException>().WithMessage("*no recognised title*");
    }

    [Theory]
    [InlineData("Quantity: 1,250.5 tonnes", 1250.5, "tonne")]
    [InlineData("Quantity: 1 bag", 1, "bag")]
    [InlineData("Quantity: 392 BAGS", 392, "bag")]
    public void Quantities_are_read_with_thousands_separators_and_a_singular_unit(string line, double quantity, string unit)
    {
        var document = DeterministicDocumentExtractor.Parse($"PACKING LIST\nPacking List No: PL-1\nContract Ref: ctr-7\n{line}");

        document.Quantity.Should().Be((decimal)quantity);
        document.QuantityUnit.Should().Be(unit);
        document.ContractReference.Should().Be("CTR-7");
    }

    [Theory]
    [InlineData("Quantity: about four hundred")]
    [InlineData("Quantity: bags 400")]
    [InlineData("Total Amount: 48,250.00")]
    [InlineData("Total Amount: CAD forty")]
    [InlineData("Invoice Date: 22/10/2026")]
    [InlineData("Gross Weight: heavy")]
    public void Values_that_do_not_fit_the_pattern_are_left_empty(string line)
    {
        var document = DeterministicDocumentExtractor.Parse($"COMMERCIAL INVOICE\nInvoice No: INV-1\n{line}");

        document.Quantity.Should().BeNull();
        document.TotalAmount.Should().BeNull();
        document.Currency.Should().BeNull();
        document.DocumentDate.Should().BeNull();
        document.GrossWeightKg.Should().BeNull();
    }

    [Fact]
    public void The_first_occurrence_of_a_repeated_label_wins()
    {
        var document = DeterministicDocumentExtractor.Parse(
            "COMMERCIAL INVOICE\nInvoice No: INV-8841\nInvoice No: INV-9999\nTotal Amount: CAD 10.00\nTotal Amount: CAD 99.00");

        document.DocumentReference.Should().Be("INV-8841");
        document.TotalAmount.Should().Be(10.00m);
    }

    [Fact]
    public async Task Extract_reads_the_pdf_text_and_returns_validated_fields()
    {
        var reader = Substitute.For<IPdfTextReader>();
        reader.ReadText(Arg.Any<ReadOnlyMemory<byte>>()).Returns(SampleText.CommercialInvoice);
        var extractor = new DeterministicDocumentExtractor(reader, new ExtractedDocumentValidator());

        var invoice = await extractor.ExtractAsync(
            new DocumentContent("bucket", "key", "etag", new byte[] { 1 }), TestContext.Current.CancellationToken);

        invoice.DocumentReference.Should().Be("INV-8841");
    }

    [Fact]
    public async Task Extract_rejects_fields_that_fail_the_schema()
    {
        var reader = Substitute.For<IPdfTextReader>();
        reader.ReadText(Arg.Any<ReadOnlyMemory<byte>>()).Returns("COMMERCIAL INVOICE\nInvoice No: INV-1\nContract Ref: CTR-1");
        var extractor = new DeterministicDocumentExtractor(reader, new ExtractedDocumentValidator());

        var extract = () => extractor.ExtractAsync(
            new DocumentContent("bucket", "key", "etag", new byte[] { 1 }), TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<DocumentUnreadableException>()).WithMessage("Extracted fields are not valid:*");
    }
}
