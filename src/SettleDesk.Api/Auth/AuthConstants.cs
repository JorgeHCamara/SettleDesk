using SettleDesk.Domain.Users;

namespace SettleDesk.Api.Auth;

public static class AuthConstants
{
    public const string RoleClaim = "role";

    /// <summary>Policy for routes that every signed-in role may use.</summary>
    public const string AnyRolePolicy = "AnyRole";

    public static readonly string[] AllRoles = Enum.GetNames<UserRole>();
}
