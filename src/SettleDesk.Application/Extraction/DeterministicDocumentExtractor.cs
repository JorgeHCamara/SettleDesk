using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using SettleDesk.Application.Documents;
using SettleDesk.Contracts.Documents;
using SettleDesk.Domain.Documents;

namespace SettleDesk.Application.Extraction;

/// <summary>
/// Rules-and-regex extractor for the "Label: value" layout of the sample documents.
/// Needs no network, so it is the default locally and in CI.
/// </summary>
public sealed partial class DeterministicDocumentExtractor(
    IPdfTextReader pdfTextReader,
    IValidator<ExtractedDocument> validator) : IDocumentExtractor
{
    private static readonly (string Title, DocumentType Type, string ReferenceLabel, string DateLabel)[] Layouts =
    [
        ("BILL OF LADING", DocumentType.BillOfLading, "Document No", "Shipped on Board"),
        ("COMMERCIAL INVOICE", DocumentType.CommercialInvoice, "Invoice No", "Invoice Date"),
        ("PACKING LIST", DocumentType.PackingList, "Packing List No", "Packing Date"),
    ];

    public Task<ExtractedDocument> ExtractAsync(DocumentContent document, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var extracted = Parse(pdfTextReader.ReadText(document.Bytes));

        var validation = validator.Validate(extracted);
        if (!validation.IsValid)
        {
            throw new DocumentUnreadableException(
                "Extracted fields are not valid: " + string.Join(" ", validation.Errors.Select(e => e.ErrorMessage)));
        }

        return Task.FromResult(extracted);
    }

    /// <summary>Parses the text of one document. Public so the rules can be tested without a PDF.</summary>
    public static ExtractedDocument Parse(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var layout = Array.Find(Layouts, l => lines.Any(line => line.Equals(l.Title, StringComparison.OrdinalIgnoreCase)));
        if (layout.Title is null)
        {
            throw new DocumentUnreadableException(
                "The document has no recognised title (BILL OF LADING, COMMERCIAL INVOICE or PACKING LIST).");
        }

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var separator = line.IndexOf(':', StringComparison.Ordinal);
            if (separator > 0 && separator < line.Length - 1)
            {
                // The first occurrence of a label wins, so a repeated label cannot overwrite a field.
                fields.TryAdd(line[..separator].Trim(), line[(separator + 1)..].Trim());
            }
        }

        var (quantity, unit) = ParseQuantity(fields.GetValueOrDefault("Quantity"));
        var (priceCurrency, unitPrice) = ParseMoney(fields.GetValueOrDefault("Unit Price"));
        var (totalCurrency, totalAmount) = ParseMoney(fields.GetValueOrDefault("Total Amount"));
        var isBillOfLading = layout.Type == DocumentType.BillOfLading;

        return new ExtractedDocument
        {
            DocumentType = layout.Type.ToString(),
            DocumentReference = fields.GetValueOrDefault(layout.ReferenceLabel) ?? string.Empty,
            ContractReference = fields.GetValueOrDefault("Contract Ref")?.ToUpperInvariant(),
            Parties = new ExtractedParties
            {
                Seller = fields.GetValueOrDefault("Seller") ?? fields.GetValueOrDefault("Shipper"),
                Buyer = fields.GetValueOrDefault("Buyer") ?? fields.GetValueOrDefault("Consignee"),
                Broker = fields.GetValueOrDefault("Broker") ?? (isBillOfLading ? fields.GetValueOrDefault("Notify Party") : null),
                Carrier = fields.GetValueOrDefault("Carrier"),
            },
            Commodity = fields.GetValueOrDefault("Description of Goods"),
            Quantity = quantity,
            QuantityUnit = unit,
            GrossWeightKg = ParseWeightKg(fields.GetValueOrDefault("Gross Weight")),
            NetWeightKg = ParseWeightKg(fields.GetValueOrDefault("Net Weight")),
            Currency = totalCurrency ?? priceCurrency,
            UnitPrice = unitPrice,
            TotalAmount = totalAmount,
            DocumentDate = ParseDate(fields.GetValueOrDefault(layout.DateLabel)),
            PortOfLoading = fields.GetValueOrDefault("Port of Loading"),
            PortOfDischarge = fields.GetValueOrDefault("Port of Discharge"),
        };
    }

    private static (decimal? Quantity, string? Unit) ParseQuantity(string? value)
    {
        if (value is null || QuantityPattern().Match(value) is not { Success: true } match)
        {
            return (null, null);
        }

        var unit = match.Groups["unit"].Value.ToLowerInvariant();
        return (ParseNumber(match.Groups["number"].Value), Singular(unit));
    }

    private static (string? Currency, decimal? Amount) ParseMoney(string? value) =>
        value is not null && MoneyPattern().Match(value) is { Success: true } match
            ? (match.Groups["currency"].Value, ParseNumber(match.Groups["number"].Value))
            : (null, null);

    private static decimal? ParseWeightKg(string? value) =>
        value is not null && WeightPattern().Match(value) is { Success: true } match
            ? ParseNumber(match.Groups["number"].Value)
            : null;

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    private static decimal? ParseNumber(string value) =>
        decimal.TryParse(
            value.Replace(",", string.Empty, StringComparison.Ordinal),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out var number)
            ? number
            : null;

    private static string Singular(string unit) =>
        unit.Length > 1 && unit.EndsWith('s') ? unit[..^1] : unit;

    [GeneratedRegex(@"^(?<number>\d[\d,]*(\.\d+)?)\s+(?<unit>[A-Za-z]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex QuantityPattern();

    [GeneratedRegex(@"^(?<currency>[A-Z]{3})\s+(?<number>\d[\d,]*(\.\d+)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex MoneyPattern();

    [GeneratedRegex(@"^(?<number>\d[\d,]*(\.\d+)?)\s*kg$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex WeightPattern();
}
