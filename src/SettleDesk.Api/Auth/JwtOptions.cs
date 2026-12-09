using System.Security.Cryptography;
using System.Text;

namespace SettleDesk.Api.Auth;

public sealed class JwtOptions
{
    public const int MinimumKeyBytes = 32;

    public required string Issuer { get; init; }

    public required string Audience { get; init; }

    public required byte[] SigningKey { get; init; }

    public required TimeSpan Expiry { get; init; }

    /// <summary>
    /// Reads the Jwt section. Without a configured key, Development generates a random key for
    /// this process (tokens stop working on restart). Any other environment refuses to start.
    /// </summary>
    public static JwtOptions FromConfiguration(IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection("Jwt");
        var configuredKey = section["SigningKey"];
        byte[] key;

        if (!string.IsNullOrWhiteSpace(configuredKey))
        {
            key = Encoding.UTF8.GetBytes(configuredKey);
            if (key.Length < MinimumKeyBytes)
            {
                throw new InvalidOperationException($"Jwt:SigningKey must be at least {MinimumKeyBytes} bytes.");
            }
        }
        else if (environment.IsDevelopment())
        {
            key = RandomNumberGenerator.GetBytes(MinimumKeyBytes * 2);
        }
        else
        {
            throw new InvalidOperationException("Jwt:SigningKey is required outside Development.");
        }

        return new JwtOptions
        {
            Issuer = section["Issuer"] ?? "settledesk",
            Audience = section["Audience"] ?? "settledesk-web",
            SigningKey = key,
            Expiry = TimeSpan.FromMinutes(section.GetValue("ExpiryMinutes", 60)),
        };
    }
}
