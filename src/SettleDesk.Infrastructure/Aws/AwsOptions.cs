using Microsoft.Extensions.Configuration;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// Where the AWS resources are. The defaults are the names the local bootstrap creates, so
/// nothing has to be configured for LocalStack beyond the endpoint.
/// </summary>
public sealed record AwsOptions
{
    public const string DefaultRegion = "ca-central-1";

    public string Region { get; init; } = DefaultRegion;

    /// <summary>Endpoint override for LocalStack. Null means the real AWS endpoints of <see cref="Region"/>.</summary>
    public Uri? ServiceUrl { get; init; }

    public string DocumentsBucket { get; init; } = "settledesk-documents";

    public string LedgerTable { get; init; } = "settledesk-ledger";

    public string MatchQueueName { get; init; } = "match-queue";

    /// <summary>
    /// Reads the Aws section. Region and endpoint fall back to AWS_REGION and AWS_ENDPOINT_URL,
    /// which the Lambda runtime and LocalStack set for a function.
    /// </summary>
    public static AwsOptions FromConfiguration(IConfiguration configuration)
    {
        var defaults = new AwsOptions();
        var serviceUrl = NullIfBlank(configuration["Aws:ServiceUrl"]) ?? NullIfBlank(configuration["AWS_ENDPOINT_URL"]);
        if (serviceUrl is not null && !Uri.TryCreate(serviceUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException($"Aws:ServiceUrl '{serviceUrl}' is not an absolute URL.");
        }

        return new AwsOptions
        {
            Region = NullIfBlank(configuration["Aws:Region"]) ?? NullIfBlank(configuration["AWS_REGION"]) ?? defaults.Region,
            ServiceUrl = serviceUrl is null ? null : new Uri(serviceUrl),
            DocumentsBucket = NullIfBlank(configuration["Aws:DocumentsBucket"]) ?? defaults.DocumentsBucket,
            LedgerTable = NullIfBlank(configuration["Aws:LedgerTable"]) ?? defaults.LedgerTable,
            MatchQueueName = NullIfBlank(configuration["Aws:MatchQueueName"]) ?? defaults.MatchQueueName,
        };
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
