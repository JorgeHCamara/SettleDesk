using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// Idempotency records in DynamoDB, partition key idempotencyKey. A claim is one conditional
/// put. The item carries a short lease while the work runs and, once completed, stays until
/// its TTL (expiresAt, epoch seconds) removes it. DynamoDB deletes expired items late, so
/// expiry is also checked in the condition.
/// </summary>
internal sealed class DynamoDbIdempotencyStore(IAmazonDynamoDB dynamoDb, AwsOptions options, TimeProvider timeProvider) : IIdempotencyStore
{
    private const string Key = "idempotencyKey";
    private const string Status = "status";
    private const string Stage = "stage";
    private const string DocumentId = "documentId";
    private const string LeaseExpiresAt = "leaseExpiresAt";
    private const string ExpiresAt = "expiresAt";
    private const string InProgress = "IN_PROGRESS";
    private const string Completed = "COMPLETED";

    public async Task<IdempotencyClaim> TryBeginAsync(string key, ProcessingStage stage, Guid documentId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        try
        {
            await dynamoDb.PutItemAsync(
                new PutItemRequest
                {
                    TableName = options.IdempotencyTable,
                    Item = new Dictionary<string, AttributeValue>
                    {
                        [Key] = Text(key),
                        [Status] = Text(InProgress),
                        [Stage] = Text(stage.ToString()),
                        [DocumentId] = Text(documentId.ToString("D")),
                        [LeaseExpiresAt] = Number(now + options.IdempotencyLease),
                        [ExpiresAt] = Number(now + options.IdempotencyTtl),
                    },
                    // Free when: never claimed, the record expired, or a worker died holding the lease.
                    ConditionExpression =
                        "attribute_not_exists(#key) OR #expiresAt < :now OR (#status = :inProgress AND #lease < :now)",
                    ExpressionAttributeNames = new Dictionary<string, string>
                    {
                        ["#key"] = Key,
                        ["#expiresAt"] = ExpiresAt,
                        ["#status"] = Status,
                        ["#lease"] = LeaseExpiresAt,
                    },
                    ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        [":now"] = Number(now),
                        [":inProgress"] = Text(InProgress),
                    },
                },
                cancellationToken);
            return IdempotencyClaim.Acquired;
        }
        catch (ConditionalCheckFailedException)
        {
            var existing = await dynamoDb.GetItemAsync(
                new GetItemRequest { TableName = options.IdempotencyTable, Key = KeyOf(key), ConsistentRead = true },
                cancellationToken);
            return existing.Item is { Count: > 0 } item && item.TryGetValue(Status, out var status) && status.S == Completed
                ? IdempotencyClaim.AlreadyCompleted
                : IdempotencyClaim.InProgress;
        }
    }

    public Task CompleteAsync(string key, CancellationToken cancellationToken) =>
        dynamoDb.UpdateItemAsync(
            new UpdateItemRequest
            {
                TableName = options.IdempotencyTable,
                Key = KeyOf(key),
                UpdateExpression = "SET #status = :completed, #expiresAt = :expiresAt REMOVE #lease",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#status"] = Status,
                    ["#expiresAt"] = ExpiresAt,
                    ["#lease"] = LeaseExpiresAt,
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":completed"] = Text(Completed),
                    [":expiresAt"] = Number(timeProvider.GetUtcNow() + options.IdempotencyTtl),
                },
            },
            cancellationToken);

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await dynamoDb.DeleteItemAsync(
                new DeleteItemRequest
                {
                    TableName = options.IdempotencyTable,
                    Key = KeyOf(key),
                    // Never delete a completed record: that would let the work run twice.
                    ConditionExpression = "#status = :inProgress",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#status"] = Status },
                    ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":inProgress"] = Text(InProgress) },
                },
                cancellationToken);
        }
        catch (ConditionalCheckFailedException)
        {
            // Completed or already gone. Nothing to give back.
        }
    }

    private static Dictionary<string, AttributeValue> KeyOf(string key) => new() { [Key] = Text(key) };

    private static AttributeValue Text(string value) => new() { S = value };

    private static AttributeValue Number(DateTimeOffset value) =>
        new() { N = value.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) };
}
