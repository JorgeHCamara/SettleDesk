namespace SettleDesk.Domain.Common;

internal static class Guard
{
    public static Guid NotEmpty(Guid value, string name) =>
        value == Guid.Empty ? throw new DomainException($"{name} is required.") : value;

    public static string NotBlank(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{name} is required.");
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength
            ? throw new DomainException($"{name} must be at most {maxLength} characters.")
            : trimmed;
    }

    public static decimal Positive(decimal value, string name) =>
        value <= 0 ? throw new DomainException($"{name} must be greater than zero.") : value;

    public static decimal NotNegative(decimal value, string name) =>
        value < 0 ? throw new DomainException($"{name} must not be negative.") : value;
}
