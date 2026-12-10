using SettleDesk.Infrastructure.Security;

namespace SettleDesk.Integration.Tests;

public class PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void A_hash_verifies_against_its_own_password_only()
    {
        var hash = _hasher.Hash("correct horse");

        _hasher.Verify("correct horse", hash).Should().BeTrue();
        _hasher.Verify("wrong horse", hash).Should().BeFalse();
    }

    [Fact]
    public void The_same_password_hashes_differently_each_time()
    {
        _hasher.Hash("correct horse").Should().NotBe(_hasher.Hash("correct horse"));
    }

    [Fact]
    public void The_hash_never_contains_the_password()
    {
        _hasher.Hash("correct horse").Should().StartWith("pbkdf2-sha256$").And.NotContain("correct horse");
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-text")]
    [InlineData("pbkdf2-sha256$abc$salt$hash")]
    [InlineData("pbkdf2-sha256$1000$not base64!$not base64!")]
    [InlineData("other-scheme$1000$c2FsdA==$aGFzaA==")]
    public void Malformed_hashes_never_verify(string storedHash)
    {
        _hasher.Verify("correct horse", storedHash).Should().BeFalse();
    }
}
