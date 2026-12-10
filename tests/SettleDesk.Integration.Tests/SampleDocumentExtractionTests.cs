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
    public async Task The_commercial_invoice_pdf_yields_INV_8841_CAD_48250_and_400_bags()
    {
        var invoice = await ExtractAsync(Samples.CommercialInvoice);

        invoice.Should().BeEquivalentTo(new ExtractedDocument
        {
            DocumentType = "CommercialInvoice",
            DocumentReference = "INV-8841",
            ContractReference = "CTR-1042",
            Parties = new ExtractedParties
            {
                Seller = "Santos Coffee Exporters Ltda",
                Buyer = "Harbour and Grain Co.",
                Broker = "Northshore Brokerage",
            },
            Commodity = "Green coffee, Santos NY 2/3",
            Quantity = 400m,
            QuantityUnit = "bag",
            Currency = "CAD",
            UnitPrice = 120.625m,
            TotalAmount = 48_250.00m,
            DocumentDate = new DateOnly(2026, 10, 22),
            PortOfLoading = "Santos",
            PortOfDischarge = "Halifax",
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
                Seller = "Santos Coffee Exporters Ltda",
                Buyer = "Harbour and Grain Co.",
                Broker = "Northshore Brokerage",
                Carrier = "Bluewater Forwarding",
            },
            Commodity = "Green coffee, Santos NY 2/3",
            Quantity = 400m,
            QuantityUnit = "bag",
            GrossWeightKg = 24_280.00m,
            NetWeightKg = 24_000.00m,
            DocumentDate = new DateOnly(2026, 10, 21),
            PortOfLoading = "Santos",
            PortOfDischarge = "Halifax",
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
                Seller = "Santos Coffee Exporters Ltda",
                Buyer = "Harbour and Grain Co.",
            },
            Commodity = "Green coffee, Santos NY 2/3",
            Quantity = 400m,
            QuantityUnit = "bag",
            GrossWeightKg = 24_280.00m,
            NetWeightKg = 24_000.00m,
            DocumentDate = new DateOnly(2026, 10, 20),
            PortOfLoading = "Santos",
            PortOfDischarge = "Halifax",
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
    public void The_Claude_provider_is_refused_until_it_exists()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Extraction:Provider"] = "Claude" })
            .Build();

        var register = () => new ServiceCollection().AddDocumentExtraction(configuration);

        register.Should().Throw<NotSupportedException>().WithMessage("*Phase 3*");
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
