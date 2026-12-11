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

    public string IngestQueueName { get; init; } = "ingest-queue";

    public string IngestDeadLetterQueueName { get; init; } = "ingest-dlq";

    public string MatchDeadLetterQueueName { get; init; } = "match-dlq";

    public string IdempotencyTable { get; init; } = "settledesk-idempotency";

    /// <summary>Holds the practice-failure flags. Only read when Lab:Enabled is true.</summary>
    public string LabTable { get; init; } = "settledesk-lab";

    public string ExtractFunctionName { get; init; } = "settledesk-extract";

    public string MatchFunctionName { get; init; } = "settledesk-match";

    /// <summary>The reconciliation state machine. Null where none is deployed; then it cannot be started by hand.</summary>
    public string? ReconciliationStateMachineArn { get; init; }

    /// <summary>How long a finished unit of work is remembered. Longer than the queues keep a message (4 days by default).</summary>
    public TimeSpan IdempotencyTtl { get; init; } = TimeSpan.FromDays(7);

    /// <summary>How long a claim is held while the work runs. Below the queue visibility timeout, so a redelivery after a crash can take over.</summary>
    public TimeSpan IdempotencyLease { get; init; } = TimeSpan.FromSeconds(60);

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
            IngestQueueName = NullIfBlank(configuration["Aws:IngestQueueName"]) ?? defaults.IngestQueueName,
            IngestDeadLetterQueueName = NullIfBlank(configuration["Aws:IngestDeadLetterQueueName"]) ?? defaults.IngestDeadLetterQueueName,
            MatchDeadLetterQueueName = NullIfBlank(configuration["Aws:MatchDeadLetterQueueName"]) ?? defaults.MatchDeadLetterQueueName,
            IdempotencyTable = NullIfBlank(configuration["Aws:IdempotencyTable"]) ?? defaults.IdempotencyTable,
            LabTable = NullIfBlank(configuration["Aws:LabTable"]) ?? defaults.LabTable,
            ExtractFunctionName = NullIfBlank(configuration["Aws:ExtractFunctionName"]) ?? defaults.ExtractFunctionName,
            MatchFunctionName = NullIfBlank(configuration["Aws:MatchFunctionName"]) ?? defaults.MatchFunctionName,
            ReconciliationStateMachineArn = NullIfBlank(configuration["Reconciliation:StateMachineArn"]),
            IdempotencyTtl = double.TryParse(
                configuration["Aws:IdempotencyTtlHours"], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var hours) && hours > 0
                ? TimeSpan.FromHours(hours)
                : defaults.IdempotencyTtl,
        };
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
