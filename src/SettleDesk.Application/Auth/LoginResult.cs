using SettleDesk.Contracts.Auth;

namespace SettleDesk.Application.Auth;

public enum LoginOutcome
{
    Success,
    Invalid,
    InvalidCredentials,
}

public sealed record LoginResult(
    LoginOutcome Outcome,
    LoginResponse? Response,
    IReadOnlyDictionary<string, string[]> Errors)
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    public static LoginResult Success(LoginResponse response) => new(LoginOutcome.Success, response, NoErrors);

    public static LoginResult Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        new(LoginOutcome.Invalid, null, errors);

    public static LoginResult InvalidCredentials() => new(LoginOutcome.InvalidCredentials, null, NoErrors);
}
