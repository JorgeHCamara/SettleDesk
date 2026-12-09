using FluentValidation;
using SettleDesk.Contracts.Auth;
using SettleDesk.Domain.Users;

namespace SettleDesk.Application.Auth;

/// <summary>Checks credentials and issues an access token.</summary>
public sealed class LoginHandler(
    IValidator<LoginRequest> validator,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    ITokenIssuer tokenIssuer)
{
    // Verified when the email is unknown, so a missing user costs the same time as a wrong password.
    private readonly Lazy<string> _decoyHash = new(() => passwordHasher.Hash(Guid.NewGuid().ToString("N")));

    public async Task<LoginResult> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            return LoginResult.Invalid(new Dictionary<string, string[]>(validation.ToDictionary()));
        }

        var user = await users.FindByEmailAsync(User.NormalizeEmail(request.Email), cancellationToken);
        var passwordMatches = passwordHasher.Verify(request.Password, user?.PasswordHash ?? _decoyHash.Value);

        if (user is null || !user.IsActive || !passwordMatches)
        {
            return LoginResult.InvalidCredentials();
        }

        var token = tokenIssuer.Issue(user);
        return LoginResult.Success(new LoginResponse(
            token.AccessToken,
            token.ExpiresAtUtc,
            new UserDto(user.Id, user.Email, user.DisplayName, user.Role.ToString())));
    }
}
