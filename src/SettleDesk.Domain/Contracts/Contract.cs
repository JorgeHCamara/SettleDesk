using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Contracts;

/// <summary>A purchase contract between a seller and a buyer, for example CTR-1042.</summary>
public sealed class Contract
{
    public const int ReferenceMaxLength = 32;
    public const int CommodityMaxLength = 100;
    public const int UnitMaxLength = 16;
    public const int CurrencyLength = 3;
    public const int IncotermMaxLength = 3;
    public const int GradeMaxLength = 50;

    private Contract()
    {
        Reference = null!;
        Commodity = null!;
        Unit = null!;
        Currency = null!;
        Incoterm = null!;
    }

    public Contract(
        Guid id,
        string reference,
        string commodity,
        decimal quantity,
        string unit,
        decimal unitPrice,
        string currency,
        string incoterm,
        Guid sellerId,
        Guid buyerId,
        DateOnly contractDate,
        string? grade = null,
        decimal? dockageAllowancePercent = null)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        Reference = Guard.NotBlank(reference, nameof(Reference), ReferenceMaxLength).ToUpperInvariant();
        Commodity = Guard.NotBlank(commodity, nameof(Commodity), CommodityMaxLength);
        Quantity = Guard.Positive(quantity, nameof(Quantity));
        Unit = Guard.NotBlank(unit, nameof(Unit), UnitMaxLength);
        UnitPrice = Guard.Positive(unitPrice, nameof(UnitPrice));
        Currency = Guard.NotBlank(currency, nameof(Currency), CurrencyLength).ToUpperInvariant();
        if (Currency.Length != CurrencyLength)
        {
            throw new DomainException("Currency must be a three-letter ISO 4217 code.");
        }

        Incoterm = Guard.NotBlank(incoterm, nameof(Incoterm), IncotermMaxLength).ToUpperInvariant();
        SellerId = Guard.NotEmpty(sellerId, nameof(SellerId));
        BuyerId = Guard.NotEmpty(buyerId, nameof(BuyerId));
        if (SellerId == BuyerId)
        {
            throw new DomainException("Seller and buyer must be different counterparties.");
        }

        ContractDate = contractDate;
        Grade = string.IsNullOrWhiteSpace(grade) ? null : Guard.NotBlank(grade, nameof(Grade), GradeMaxLength);
        if (dockageAllowancePercent is < 0 or > 100)
        {
            throw new DomainException("Dockage allowance must be between 0 and 100 percent.");
        }

        DockageAllowancePercent = dockageAllowancePercent;
    }

    public Guid Id { get; private set; }

    public string Reference { get; private set; }

    public string Commodity { get; private set; }

    public decimal Quantity { get; private set; }

    public string Unit { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>ISO 4217 currency code.</summary>
    public string Currency { get; private set; }

    public string Incoterm { get; private set; }

    public Guid SellerId { get; private set; }

    public Guid BuyerId { get; private set; }

    public DateOnly ContractDate { get; private set; }

    /// <summary>The grade the contract is priced for, for example "No. 1 Canada". Null when the contract names none.</summary>
    public string? Grade { get; private set; }

    /// <summary>
    /// Dockage (foreign material removed by cleaning) the price already covers, in percent of
    /// the delivered weight. Null when the contract has no quality terms.
    /// </summary>
    public decimal? DockageAllowancePercent { get; private set; }

    /// <summary>Contract value at the agreed quantity, rounded to cents.</summary>
    public decimal TotalValue => Math.Round(Quantity * UnitPrice, 2, MidpointRounding.ToEven);
}
