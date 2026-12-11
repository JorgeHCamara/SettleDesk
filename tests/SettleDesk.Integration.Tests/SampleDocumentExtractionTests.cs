using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Contracts.Documents;
using SettleDesk.Infrastructure;

namespace SettleDesk.Integration.Tests;

/// <summary>The deterministic extractor against every generated file in samples/documents, through the real PDF reader.</summary>
public sealed class SampleDocumentExtractionTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly IDocumentExtractor _extractor;

    public SampleDocumentExtractionTests()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Extraction:Provider"] = "Deterministic" })
            .Build();
        _services = new ServiceCollection().AddApplication().AddDocumentExtraction(configuration).BuildServiceProvider();
        _extractor = _services.GetRequiredService<IDocumentExtractor>();
    }

    public void Dispose() => _services.Dispose();

    private Task<ExtractedDocument> ExtractAsync(string fileName) =>
        _extractor.ExtractAsync(
            new DocumentContent("bucket", fileName, "etag", Samples.Read(fileName)), TestContext.Current.CancellationToken);

    [Fact]
    public async Task The_commercial_invoice_pdf_yields_INV_8841_CAD_288000_and_400_bags()
    {
        var invoice = await ExtractAsync(Samples.CommercialInvoice);

        invoice.Should().BeEquivalentTo(new ExtractedDocument
        {
            DocumentType = "CommercialInvoice",
            DocumentReference = "INV-8841",
            ContractReference = "CTR-1042",
            Parties = new ExtractedParties
            {
                Seller = "Wascana Plains Grain Co-operative",
                Buyer = "Harbour and Grain Terminals Ltd.",
                Broker = "Northshore Grain Brokerage",
            },
            Commodity = "Canola, No. 1 Canada",
            Quantity = 400m,
            QuantityUnit = "tonne",
            Currency = "CAD",
            UnitPrice = 720.00m,
            TotalAmount = 288_000.00m,
            DocumentDate = new DateOnly(2026, 10, 22),
            PortOfLoading = "Moose Jaw",
            PortOfDischarge = "Vancouver",
        });
    }

    [Fact]
    public async Task The_bill_of_lading_pdf_yields_BL_20417_with_weights_and_carrier()
    {
        var billOfLading = await ExtractAsync(Samples.BillOfLading);

        billOfLading.Should().BeEquivalentTo(new ExtractedDocument
        {
            DocumentType = "BillOfLading",
            DocumentReference = "BL-20417",
            ContractReference = "CTR-1042",
            Parties = new ExtractedParties
            {
                Seller = "Wascana Plains Grain Co-operative",
                Buyer = "Harbour and Grain Terminals Ltd.",
                Broker = "Northshore Grain Brokerage",
                Carrier = "Bluewater Rail Logistics",
            },
            Commodity = "Canola, No. 1 Canada",
            Quantity = 400m,
            QuantityUnit = "tonne",
            GrossWeightKg = 526_000.00m,
            NetWeightKg = 400_000.00m,
            DocumentDate = new DateOnly(2026, 10, 21),
            PortOfLoading = "Moose Jaw",
            PortOfDischarge = "Vancouver",
        });
    }

    [Fact]
    public async Task The_packing_list_pdf_yields_PL_5530_with_400_bags()
    {
        var packingList = await ExtractAsync(Samples.PackingList);

        packingList.Should().BeEquivalentTo(new ExtractedDocument
        {
            DocumentType = "PackingList",
            DocumentReference = "PL-5530",
            ContractReference = "CTR-1042",
            Parties = new ExtractedParties
            {
                Seller = "Wascana Plains Grain Co-operative",
                Buyer = "Harbour and Grain Terminals Ltd.",
            },
            Commodity = "Canola, No. 1 Canada",
            Quantity = 400m,
            QuantityUnit = "tonne",
            GrossWeightKg = 526_000.00m,
            NetWeightKg = 400_000.00m,
            DocumentDate = new DateOnly(2026, 10, 20),
            PortOfLoading = "Moose Jaw",
            PortOfDischarge = "Vancouver",
        });
    }

    [Fact]
    public async Task The_corrupt_pdf_is_unreadable()
    {
        var extract = () => ExtractAsync(Samples.Corrupt);

        (await extract.Should().ThrowAsync<DocumentUnreadableException>()).WithMessage("The file is not a readable PDF.");
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D })]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })]
    public async Task Bytes_that_are_not_a_pdf_are_unreadable(byte[] bytes)
    {
        var extract = () => _extractor.ExtractAsync(
            new DocumentContent("bucket", "key", "etag", bytes), TestContext.Current.CancellationToken);

        await extract.Should().ThrowAsync<DocumentUnreadableException>();
    }

    [Fact]
    public void An_unknown_provider_is_a_configuration_error()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Extraction:Provider"] = "Magic" })
            .Build();

        var register = () => new ServiceCollection().AddDocumentExtraction(configuration);

        register.Should().Throw<InvalidOperationException>().WithMessage("*Deterministic or Claude*");
    }
}
