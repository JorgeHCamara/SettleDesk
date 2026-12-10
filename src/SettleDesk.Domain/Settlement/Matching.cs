using System.Globalization;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;

namespace SettleDesk.Domain.Settlement;

/// <summary>The fields of an invoice that matching looks at.</summary>
public sealed record InvoiceFacts(
    string Reference,
    string? ContractReference,
    string? SellerName,
    string? Commodity,
    decimal Quantity,
    decimal? Amount,
    string? Currency,
    DateOnly? DocumentDate);

/// <summary>A contract with the name of its seller, as needed to resolve an invoice without a usable reference.</summary>
public sealed record ContractCandidate(Contract Contract, string SellerName);

public sealed record MatchingPolicy
{
    public const decimal DefaultTolerancePercent = 0.5m;
    public const int DefaultDateWindowDays = 120;

    /// <summary>How far a quantity or an amount may be from the expected value, in percent of the expected value.</summary>
    public decimal TolerancePercent { get; init; } = DefaultTolerancePercent;

    /// <summary>How many days an invoice date may be from the contract date when the contract is found without its reference.</summary>
    public int DateWindowDays { get; init; } = DefaultDateWindowDays;
}

/// <summary>A difference found by <see cref="InvoiceMatcher"/>. It becomes a <see cref="Discrepancy"/> on the invoice.</summary>
public sealed record MatchFinding(DiscrepancyType Type, string Expected, string Actual, string Detail);

public static class Tolerance
{
    /// <summary>
    /// True when <paramref name="actual"/> is within <paramref name="tolerancePercent"/> percent of
    /// <paramref name="expected"/>. The edge is inside: exactly 0.5 percent off passes at 0.5.
    /// </summary>
    public static bool IsWithin(decimal expected, decimal actual, decimal tolerancePercent)
    {
        if (tolerancePercent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerancePercent), "Tolerance must not be negative.");
        }

        // Compared as |difference| * 100 <= |expected| * percent, so no division rounds the edge away.
        return Math.Abs(actual - expected) * 100m <= Math.Abs(expected) * tolerancePercent;
    }
}

/// <summary>Uppercase letters and digits only, so names compare the same however they were typed.</summary>
public static class TextKey
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Concat(value.Where(char.IsLetterOrDigit)).ToUpperInvariant();
    }
}

public static class ContractResolver
{
    /// <summary>
    /// Finds the contract an invoice belongs to: by reference first, then by seller, commodity
    /// and a date window. The fallback only answers when exactly one contract fits.
    /// </summary>
    public static ContractCandidate? Resolve(InvoiceFacts invoice, IReadOnlyCollection<ContractCandidate> candidates, MatchingPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(policy);

        var reference = TextKey.Normalize(invoice.ContractReference);
        if (reference.Length > 0)
        {
            var byReference = candidates.FirstOrDefault(c => TextKey.Normalize(c.Contract.Reference) == reference);
            if (byReference is not null)
            {
                return byReference;
            }
        }

        var seller = TextKey.Normalize(invoice.SellerName);
        var commodity = TextKey.Normalize(invoice.Commodity);
        if (seller.Length == 0 || commodity.Length == 0 || invoice.DocumentDate is not { } documentDate)
        {
            return null;
        }

        var fitting = candidates
            .Where(c => TextKey.Normalize(c.SellerName) == seller
                && TextKey.Normalize(c.Contract.Commodity) == commodity
                && Math.Abs(documentDate.DayNumber - c.Contract.ContractDate.DayNumber) <= policy.DateWindowDays)
            .Take(2)
            .ToList();
        return fitting.Count == 1 ? fitting[0] : null;
    }
}

public static class DeliverySelector
{
    /// <summary>
    /// The delivery an invoice is compared with: the one whose quantity (realized, or planned
    /// while pending) is nearest the invoiced quantity; the earliest planned arrival wins a tie.
    /// </summary>
    public static Delivery? Select(decimal invoicedQuantity, IEnumerable<Delivery> deliveries)
    {
        ArgumentNullException.ThrowIfNull(deliveries);
        return deliveries
            .OrderBy(d => Math.Abs(InvoiceMatcher.DeliveredQuantity(d) - invoicedQuantity))
            .ThenBy(d => d.PlannedArrival)
            .ThenBy(d => d.Id)
            .FirstOrDefault();
    }
}

/// <summary>The matching rules. Pure functions: same input, same findings.</summary>
public static class InvoiceMatcher
{
    /// <summary>Realized quantity once the shipper has confirmed arrival, planned quantity until then.</summary>
    public static decimal DeliveredQuantity(Delivery delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        return delivery.RealizedQuantity ?? delivery.PlannedQuantity;
    }

    /// <summary>
    /// Compares an invoice with its contract and delivery. An empty list means the invoice matches.
    /// Quantity is compared with the delivery (or the contract when there is no delivery);
    /// amount is compared with the invoiced quantity at the contract price, in the contract currency.
    /// </summary>
    public static IReadOnlyList<MatchFinding> Evaluate(InvoiceFacts invoice, Contract? contract, Delivery? delivery, MatchingPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(policy);

        if (contract is null)
        {
            var asked = string.IsNullOrWhiteSpace(invoice.ContractReference) ? "no contract reference" : invoice.ContractReference.Trim();
            return
            [
                new MatchFinding(
                    DiscrepancyType.MissingContract,
                    "a known contract",
                    asked,
                    $"No contract was found for invoice {invoice.Reference}."),
            ];
        }

        var findings = new List<MatchFinding>();

        var expectedQuantity = delivery is null ? contract.Quantity : DeliveredQuantity(delivery);
        if (!Tolerance.IsWithin(expectedQuantity, invoice.Quantity, policy.TolerancePercent))
        {
            var basis = delivery switch
            {
                null => "contract quantity",
                { RealizedQuantity: not null } => "realized delivery",
                _ => "planned delivery",
            };
            findings.Add(new MatchFinding(
                DiscrepancyType.QuantityMismatch,
                $"{Number(expectedQuantity)} {contract.Unit}",
                $"{Number(invoice.Quantity)} {contract.Unit}",
                $"Invoice {invoice.Reference} bills {Number(invoice.Quantity)} {contract.Unit}; the {basis} for {contract.Reference} is {Number(expectedQuantity)}."));
        }

        var expectedAmount = Math.Round(invoice.Quantity * contract.UnitPrice, 2, MidpointRounding.ToEven);
        var currency = string.IsNullOrWhiteSpace(invoice.Currency) ? null : invoice.Currency.Trim().ToUpperInvariant();
        if (invoice.Amount is not { } amount)
        {
            findings.Add(new MatchFinding(
                DiscrepancyType.AmountMismatch,
                Money(contract.Currency, expectedAmount),
                "no total amount",
                $"Invoice {invoice.Reference} has no total amount."));
        }
        else if (currency != contract.Currency)
        {
            findings.Add(new MatchFinding(
                DiscrepancyType.AmountMismatch,
                Money(contract.Currency, expectedAmount),
                Money(currency ?? "no currency", amount),
                $"Invoice {invoice.Reference} is in {currency ?? "no currency"}; contract {contract.Reference} is in {contract.Currency}."));
        }
        else if (!Tolerance.IsWithin(expectedAmount, amount, policy.TolerancePercent))
        {
            findings.Add(new MatchFinding(
                DiscrepancyType.AmountMismatch,
                Money(contract.Currency, expectedAmount),
                Money(contract.Currency, amount),
                $"Invoice {invoice.Reference} totals {Money(contract.Currency, amount)}; {Number(invoice.Quantity)} {contract.Unit} at {contract.UnitPrice.ToString("0.####", CultureInfo.InvariantCulture)} is {Money(contract.Currency, expectedAmount)}."));
        }

        return findings;
    }

    private static string Number(decimal value) => value.ToString("#,0.####", CultureInfo.InvariantCulture);

    private static string Money(string currency, decimal amount) =>
        $"{currency} {amount.ToString("#,0.00", CultureInfo.InvariantCulture)}";
}
