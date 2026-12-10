using NSubstitute;
using SettleDesk.Application.Auth;
using SettleDesk.Contracts.Auth;
using SettleDesk.Domain.Users;

namespace SettleDesk.Application.Tests;

public class LoginHandlerTests
{
    private const string Email = "marcus@settledesk.test";
    private const string Password = "correct horse";
    private const string StoredHash = "stored-hash";

    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly ITokenIssuer _tokens = Substitute.For<ITokenIssuer>();
    private readonly User _marcus = new(Guid.NewGuid(), Email, "Marcus Bell", UserRole.Analyst, StoredHash, null);
    private readonly DateTimeOffset _expires = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public LoginHandlerTests()
    {
        _hasher.Hash(Arg.Any<string>()).Returns("decoy-hash");
        _hasher.Verify(Password, StoredHash).Returns(true);
        _tokens.Issue(Arg.Any<User>()).Returns(new IssuedToken("token-value", _expires));
        _users.FindByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_marcus);
    }

    private LoginHandler Handler() => new(new LoginRequestValidator(), _users, _hasher, _tokens);

    [Fact]
    public async Task Correct_credentials_return_a_token_and_the_user()
    {
        var result = await Handler().HandleAsync(new LoginRequest(Email, Password), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.Success);
        result.Response!.AccessToken.Should().Be("token-value");
        result.Response.ExpiresAtUtc.Should().Be(_expires);
        result.Response.User.Should().Be(new UserDto(_marcus.Id, Email, "Marcus Bell", "Analyst"));
    }

    [Fact]
    public async Task Email_lookup_ignores_case_and_surrounding_spaces()
    {
        var result = await Handler().HandleAsync(new LoginRequest("Marcus@SettleDesk.TEST", Password), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.Success);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_without_issuing_a_token()
    {
        var result = await Handler().HandleAsync(new LoginRequest(Email, "wrong"), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.InvalidCredentials);
        result.Response.Should().BeNull();
        _tokens.DidNotReceive().Issue(Arg.Any<User>());
    }

    [Fact]
    public async Task Unknown_email_is_rejected_and_still_verifies_a_decoy_hash()
    {
        var result = await Handler().HandleAsync(new LoginRequest("nobody@settledesk.test", Password), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.InvalidCredentials);
        _hasher.Received(1).Verify(Password, "decoy-hash");
    }

    [Fact]
    public async Task Inactive_user_is_rejected_even_with_the_right_password()
    {
        _marcus.Deactivate();

        var result = await Handler().HandleAsync(new LoginRequest(Email, Password), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.InvalidCredentials);
    }

    [Theory]
    [InlineData("", "password", "Email")]
    [InlineData("not-an-email", "password", "Email")]
    [InlineData("marcus@settledesk.test", "", "Password")]
    public async Task Malformed_requests_fail_validation_before_any_lookup(string email, string password, string field)
    {
        var result = await Handler().HandleAsync(new LoginRequest(email, password), CancellationToken.None);

        result.Outcome.Should().Be(LoginOutcome.Invalid);
        result.Errors.Should().ContainKey(field);
        await _users.DidNotReceive().FindByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
