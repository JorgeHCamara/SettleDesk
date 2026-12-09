using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Users;

/// <summary>Someone who can sign in. External users belong to a counterparty, desk staff do not.</summary>
public sealed class User
{
    public const int EmailMaxLength = 254;
    public const int DisplayNameMaxLength = 100;
    public const int PasswordHashMaxLength = 256;

    private User()
    {
        Email = null!;
        DisplayName = null!;
        PasswordHash = null!;
    }

    public User(Guid id, string email, string displayName, UserRole role, string passwordHash, Guid? counterpartyId)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        Email = NormalizeEmail(email);
        DisplayName = Guard.NotBlank(displayName, nameof(DisplayName), DisplayNameMaxLength);
        Role = Enum.IsDefined(role) ? role : throw new DomainException("User role is not valid.");
        PasswordHash = Guard.NotBlank(passwordHash, nameof(PasswordHash), PasswordHashMaxLength);
        CounterpartyId = counterpartyId == Guid.Empty
            ? throw new DomainException("CounterpartyId must be a real id or null.")
            : counterpartyId;
        IsActive = true;
    }

    public Guid Id { get; private set; }

    /// <summary>Stored trimmed and lower-cased so lookups are portable across databases.</summary>
    public string Email { get; private set; }

    public string DisplayName { get; private set; }

    public UserRole Role { get; private set; }

    public string PasswordHash { get; private set; }

    public Guid? CounterpartyId { get; private set; }

    public bool IsActive { get; private set; }

    public static string NormalizeEmail(string? email)
    {
        var normalized = Guard.NotBlank(email, nameof(Email), EmailMaxLength).ToLowerInvariant();
        return normalized.Contains('@', StringComparison.Ordinal)
            ? normalized
            : throw new DomainException("Email is not valid.");
    }

    public void Deactivate() => IsActive = false;
}
