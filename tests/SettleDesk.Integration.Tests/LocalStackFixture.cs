using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.SQS;
using Amazon.SQS.Model;
using Testcontainers.LocalStack;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// One LocalStack for the test run, with the same resources the local bootstrap creates:
/// the documents bucket, ingest-queue and match-queue with their dead-letter queues
/// (maxReceiveCount 3), the ledger and idempotency tables and the S3 notification on incoming/.
///
/// LocalStack needs LOCALSTACK_AUTH_TOKEN (free Hobby plan). Without it these tests are
/// skipped, not passed. SETTLEDESK_TEST_AWS_ENDPOINT points the tests at a LocalStack that
/// is already running (for example the one from docker compose) instead of starting one.
/// </summary>
public sealed class LocalStackFixture : IAsyncLifetime
{
    public const string Region = "ca-central-1";
    public const int MaxReceiveCount = 3;

    /// <summary>Short on purpose, so the dead-letter path takes seconds instead of minutes.</summary>
    public const int VisibilityTimeoutSeconds = 2;

    // Same image tag as docker-compose.yml.
    private const string Image = "localstack/localstack:2026.11.2";

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..8];
    private LocalStackContainer? _container;

    public string? SkipReason { get; private set; }

    public string ServiceUrl { get; private set; } = string.Empty;

    public string Bucket => $"settledesk-documents-{_suffix}";

    public string LedgerTable => $"settledesk-ledger-{_suffix}";

    public string IdempotencyTable => $"settledesk-idempotency-{_suffix}";

    public string MatchQueueName => $"match-queue-{_suffix}";

    public string MatchDeadLetterQueueName => $"match-dlq-{_suffix}";

    public string IngestQueueName => $"ingest-queue-{_suffix}";

    public string IngestDeadLetterQueueName => $"ingest-dlq-{_suffix}";

    public string IngestQueueUrl { get; private set; } = string.Empty;

    public string IngestDlqUrl { get; private set; } = string.Empty;

    public string MatchQueueUrl { get; private set; } = string.Empty;

    public string MatchDlqUrl { get; private set; } = string.Empty;

    public IAmazonS3 S3 { get; private set; } = null!;

    public IAmazonSQS Sqs { get; private set; } = null!;

    public IAmazonDynamoDB DynamoDb { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var endpoint = Environment.GetEnvironmentVariable("SETTLEDESK_TEST_AWS_ENDPOINT");
        var token = Environment.GetEnvironmentVariable("LOCALSTACK_AUTH_TOKEN");
        if (string.IsNullOrWhiteSpace(endpoint) && string.IsNullOrWhiteSpace(token))
        {
            SkipReason = "LocalStack is not available: set LOCALSTACK_AUTH_TOKEN (or SETTLEDESK_TEST_AWS_ENDPOINT) to run the pipeline tests.";
            return;
        }

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            _container = new LocalStackBuilder(Image).WithEnvironment("LOCALSTACK_AUTH_TOKEN", token).Build();
            await _container.StartAsync();
            endpoint = _container.GetConnectionString();
        }

        ServiceUrl = endpoint;

        // LocalStack accepts any credentials. These are not real keys.
        var credentials = new BasicAWSCredentials("test", "test");
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");

        S3 = new AmazonS3Client(credentials, new AmazonS3Config { ServiceURL = endpoint, AuthenticationRegion = Region, ForcePathStyle = true });
        Sqs = new AmazonSQSClient(credentials, new AmazonSQSConfig { ServiceURL = endpoint, AuthenticationRegion = Region });
        DynamoDb = new AmazonDynamoDBClient(credentials, new AmazonDynamoDBConfig { ServiceURL = endpoint, AuthenticationRegion = Region });

        await CreateResourcesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        S3?.Dispose();
        Sqs?.Dispose();
        DynamoDb?.Dispose();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private async Task CreateResourcesAsync()
    {
        (IngestQueueUrl, IngestDlqUrl, var ingestArn) = await CreateQueueWithDlqAsync(IngestQueueName, IngestDeadLetterQueueName);
        (MatchQueueUrl, MatchDlqUrl, _) = await CreateQueueWithDlqAsync(MatchQueueName, MatchDeadLetterQueueName);

        await DynamoDb.CreateTableAsync(new CreateTableRequest
        {
            TableName = LedgerTable,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            AttributeDefinitions = [new AttributeDefinition("documentId", ScalarAttributeType.S)],
            KeySchema = [new KeySchemaElement("documentId", KeyType.HASH)],
        });

        await DynamoDb.CreateTableAsync(new CreateTableRequest
        {
            TableName = IdempotencyTable,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            AttributeDefinitions = [new AttributeDefinition("idempotencyKey", ScalarAttributeType.S)],
            KeySchema = [new KeySchemaElement("idempotencyKey", KeyType.HASH)],
        });
        await DynamoDb.UpdateTimeToLiveAsync(new UpdateTimeToLiveRequest
        {
            TableName = IdempotencyTable,
            TimeToLiveSpecification = new TimeToLiveSpecification { AttributeName = "expiresAt", Enabled = true },
        });

        await S3.PutBucketAsync(new PutBucketRequest { BucketName = Bucket, BucketRegionName = Region });
        await S3.PutBucketNotificationAsync(new PutBucketNotificationRequest
        {
            BucketName = Bucket,
            QueueConfigurations =
            [
                new QueueConfiguration
                {
                    Queue = ingestArn,
                    Events = [EventType.ObjectCreatedAll],
                    Filter = new Filter
                    {
                        S3KeyFilter = new S3KeyFilter { FilterRules = [new FilterRule("prefix", "incoming/")] },
                    },
                },
            ],
        });
    }

    private async Task<(string QueueUrl, string DlqUrl, string QueueArn)> CreateQueueWithDlqAsync(string queueName, string dlqName)
    {
        var dlqUrl = (await Sqs.CreateQueueAsync(dlqName)).QueueUrl;
        var dlqArn = await ArnOfAsync(dlqUrl);
        var queueUrl = (await Sqs.CreateQueueAsync(new CreateQueueRequest
        {
            QueueName = queueName,
            Attributes = new Dictionary<string, string>
            {
                ["VisibilityTimeout"] = VisibilityTimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["RedrivePolicy"] = $$"""{"deadLetterTargetArn":"{{dlqArn}}","maxReceiveCount":"{{MaxReceiveCount}}"}""",
            },
        })).QueueUrl;
        return (queueUrl, dlqUrl, await ArnOfAsync(queueUrl));
    }

    private async Task<string> ArnOfAsync(string queueUrl) =>
        (await Sqs.GetQueueAttributesAsync(queueUrl, ["QueueArn"])).Attributes["QueueArn"];
}

[CollectionDefinition(Name)]
public sealed class LocalStackCollection : ICollectionFixture<LocalStackFixture>
{
    public const string Name = "localstack";
}
