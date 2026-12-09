using SettleDesk.Domain.Users;

namespace SettleDesk.Application.Auth;

public interface ITokenIssuer
{
    IssuedToken Issue(User user);
}

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAtUtc);
