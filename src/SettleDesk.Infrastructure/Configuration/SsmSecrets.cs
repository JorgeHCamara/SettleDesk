using Amazon;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Microsoft.Extensions.Configuration;
using SettleDesk.Infrastructure.Aws;

namespace SettleDesk.Infrastructure.Configuration;

/// <summary>
/// Reads the secrets of a deployed host from SSM Parameter Store (SecureString) when
/// Secrets:SsmPrefix is set, for example "/settledesk/". Locally the prefix is empty and the
/// values come from environment variables. Nothing is logged and nothing is written to disk.
/// </summary>
public static class SsmSecrets
{
    /// <summary>Parameter name (after the prefix) to configuration key.</summary>
    private static readonly Dictionary<string, string> Keys = new(StringComparer.Ordinal)
    {
        ["jwt-signing-key"] = "Jwt:SigningKey",
        ["seed-user-password"] = "Seed:UserPassword",
        ["anthropic-api-key"] = "ANTHROPIC_API_KEY",
    };

    /// <summary>The configuration values found under the prefix. Empty when no prefix is set.</summary>
    public static async Task<IReadOnlyDictionary<string, string?>> LoadAsync(
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var prefix = configuration["Secrets:SsmPrefix"];
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return new Dictionary<string, string?>();
        }

        var options = AwsOptions.FromConfiguration(configuration);
        var config = new AmazonSimpleSystemsManagementConfig();
        if (options.ServiceUrl is null)
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }
        else
        {
            config.ServiceURL = options.ServiceUrl.ToString();
            config.AuthenticationRegion = options.Region;
        }

        using var client = new AmazonSimpleSystemsManagementClient(config);
        return await LoadAsync(client, prefix.Trim(), cancellationToken);
    }

    internal static async Task<IReadOnlyDictionary<string, string?>> LoadAsync(
        IAmazonSimpleSystemsManagement client,
        string prefix,
        CancellationToken cancellationToken)
    {
        var path = prefix.EndsWith('/') ? prefix : prefix + "/";
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? nextToken = null;
        do
        {
            var response = await client.GetParametersByPathAsync(
                new GetParametersByPathRequest
                {
                    // The API wants the path without the trailing slash, except for the root.
                    Path = path.Length > 1 ? path.TrimEnd('/') : path,
                    WithDecryption = true,
                    Recursive = false,
                    NextToken = nextToken,
                },
                cancellationToken);
            foreach (var parameter in response.Parameters ?? [])
            {
                var name = parameter.Name[(parameter.Name.LastIndexOf('/') + 1)..];
                if (Keys.TryGetValue(name, out var key))
                {
                    values[key] = parameter.Value;
                }
            }

            nextToken = string.IsNullOrEmpty(response.NextToken) ? null : response.NextToken;
        }
        while (nextToken is not null);

        return values;
    }
}
