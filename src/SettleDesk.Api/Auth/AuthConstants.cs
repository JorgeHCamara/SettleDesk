using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Auth;

public static class AuthConstants
{
    public const string RoleClaim = "role";

    /// <summary>Policy for routes that every signed-in role may use.</summary>
    public const string AnyRolePolicy = "AnyRole";

    /// <summary>Where the web app repeats the bearer token, for hosts whose edge rewrites Authorization.</summary>
    public const string AlternateAuthorizationHeader = "X-SettleDesk-Authorization";

    public static readonly string[] AllRoles = Enum.GetNames<UserRole>();
}
