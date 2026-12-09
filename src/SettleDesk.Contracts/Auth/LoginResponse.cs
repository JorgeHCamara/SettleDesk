namespace SettleDesk.Contracts.Auth;

public sealed record LoginResponse(string AccessToken, DateTimeOffset ExpiresAtUtc, UserDto User);

public sealed record UserDto(Guid Id, string Email, string DisplayName, string Role);
