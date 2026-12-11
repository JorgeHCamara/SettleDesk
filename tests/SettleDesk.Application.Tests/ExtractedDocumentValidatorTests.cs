using SettleDesk.Application.Extraction;
using SettleDesk.Contracts.Documents;
using SettleDesk.Testing;

namespace SettleDesk.Application.Tests;

public class ExtractedDocumentValidatorTests
{
    private static readonly ExtractedDocumentValidator Validator = new();

    private static ExtractedDocument Invoice() => DeterministicDocumentExtractor.Parse(SampleText.CommercialInvoice);

    [Theory]
    [InlineData(SampleText.CommercialInvoice)]
    [InlineData(SampleText.BillOfLading)]
    [InlineData(SampleText.PackingList)]
    public void Every_sample_document_passes(string text)
    {
        Validator.Validate(DeterministicDocumentExtractor.Parse(text)).IsValid.Should().BeTrue();
    }

    public static TheoryData<string, ExtractedDocument> InvalidDocuments() => new()
    {
        { "DocumentType", Invoice() with { DocumentType = "Unknown" } },
        { "DocumentType", Invoice() with { DocumentType = "Receipt" } },
        { "DocumentReference", Invoice() with { DocumentReference = "" } },
        { "ContractReference", Invoice() with { ContractReference = null } },
        { "Quantity", Invoice() with { Quantity = null } },
        { "Quantity", Invoice() with { Quantity = 0m } },
        { "QuantityUnit", Invoice() with { QuantityUnit = null } },
        { "Currency", Invoice() with { Currency = "cad" } },
        { "Currency", Invoice() with { Currency = null } },
        { "TotalAmount", Invoice() with { TotalAmount = null } },
        { "TotalAmount", Invoice() with { TotalAmount = -1m } },
        { "Parties.Seller", Invoice() with { Parties = new ExtractedParties { Buyer = "Harbour and Grain Terminals Ltd." } } },
        { "Parties.Buyer", Invoice() with { Parties = new ExtractedParties { Seller = "Wascana Plains Grain Co-operative" } } },
        { "GrossWeightKg", Invoice() with { GrossWeightKg = 0m } },
        { "NetWeightKg", Invoice() with { NetWeightKg = -5m } },
    };

    [Theory]
    [MemberData(nameof(InvalidDocuments))]
    public void A_document_that_breaks_the_schema_is_rejected(string property, ExtractedDocument document)
    {
        var result = Validator.Validate(document);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == property);
    }

    [Fact]
    public void Money_is_only_required_on_an_invoice()
    {
        var packingList = DeterministicDocumentExtractor.Parse(SampleText.PackingList);

        packingList.TotalAmount.Should().BeNull();
        Validator.Validate(packingList).IsValid.Should().BeTrue();
    }
}
