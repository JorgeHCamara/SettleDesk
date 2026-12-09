using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Counterparties;

/// <summary>A company that takes part in a trade: supplier, shipper, broker or forwarder.</summary>
public sealed class Counterparty
{
    public const int NameMaxLength = 200;
    public const int CountryLength = 2;

    private Counterparty()
    {
        Name = null!;
        Country = null!;
    }

    public Counterparty(Guid id, string name, CounterpartyType type, string country)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        Name = Guard.NotBlank(name, nameof(Name), NameMaxLength);
        Type = Enum.IsDefined(type) ? type : throw new DomainException("Counterparty type is not valid.");
        Country = Guard.NotBlank(country, nameof(Country), CountryLength).ToUpperInvariant();
        if (Country.Length != CountryLength)
        {
            throw new DomainException("Country must be a two-letter ISO 3166 code.");
        }
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public CounterpartyType Type { get; private set; }

    /// <summary>ISO 3166-1 alpha-2 country code.</summary>
    public string Country { get; private set; }
}
