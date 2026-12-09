using SettleDesk.Domain.Users;

namespace SettleDesk.Application.Auth;

public interface IUserRepository
{
    /// <summary>Finds a user by normalized (trimmed, lower-case) email.</summary>
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);
}
