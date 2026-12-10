using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// The processing ledger in DynamoDB. One item per document, partition key documentId.
/// Every write is a single-item operation, so concurrent writers (the API and a worker)
/// cannot lose each other's attempts.
/// </summary>
internal sealed class DynamoDbLedger(IAmazonDynamoDB dynamoDb, AwsOptions options) : ILedger
{
    private const string DocumentId = "documentId";
    private const string SubmissionId = "submissionId";
    private const string Status = "status";
    private const string Bucket = "bucket";
    private const string StorageKey = "storageKey";
    private const string UpdatedAt = "updatedAt";
    private const string Attempts = "attempts";
    private const string ExtractionResult = "extractionResult";
    private const string IdempotencyKeyName = "idempotencyKey";

    public async Task<bool> CreateAsync(LedgerItem item, CancellationToken cancellationToken)
    {
        try
        {
            await dynamoDb.PutItemAsync(
                new PutItemRequest
                {
                    TableName = options.LedgerTable,
                    Item = new Dictionary<string, AttributeValue>
                    {
                        [DocumentId] = Text(item.DocumentId.ToString("D")),
                        [SubmissionId] = Text(item.SubmissionId.ToString("D")),
                        [Status] = Text(item.Status.ToWire()),
                        [Bucket] = Text(item.Bucket),
                        [StorageKey] = Text(item.StorageKey),
                        [UpdatedAt] = Text(Format(item.UpdatedAt)),
                        [Attempts] = List([.. item.Attempts.Select(ToAttribute)]),
                    },
                    ConditionExpression = "attribute_not_exists(#id)",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#id"] = DocumentId },
                },
                cancellationToken);
            return true;
        }
        catch (ConditionalCheckFailedException)
        {
            return false;
        }
    }

    public async Task RecordAttemptAsync(LedgerUpdate update, CancellationToken cancellationToken)
    {
        var names = new Dictionary<string, string>
        {
            ["#submissionId"] = SubmissionId,
            ["#status"] = Status,
            ["#updatedAt"] = UpdatedAt,
        };
        var values = new Dictionary<string, AttributeValue>
        {
            [":submissionId"] = Text(update.SubmissionId.ToString("D")),
            [":updatedAt"] = Text(Format(update.Attempt?.At ?? DateTimeOffset.UtcNow)),
        };
        var assignments = new List<string>
        {
            "#submissionId = if_not_exists(#submissionId, :submissionId)",
            "#updatedAt = :updatedAt",
        };

        if (update.NewStatus is { } status)
        {
            values[":status"] = Text(status.ToWire());
            assignments.Add("#status = :status");
        }
        else
        {
            values[":status"] = Text(LedgerStatus.Received.ToWire());
            assignments.Add("#status = if_not_exists(#status, :status)");
        }

        if (update.Attempt is { } attempt)
        {
            names["#attempts"] = Attempts;
            values[":attempt"] = List([ToAttribute(attempt)]);
            values[":none"] = List([]);
            assignments.Add("#attempts = list_append(if_not_exists(#attempts, :none), :attempt)");
        }

        AddOptional(Bucket, update.Bucket, keepExisting: true);
        AddOptional(StorageKey, update.StorageKey, keepExisting: true);
        AddOptional(ExtractionResult, update.ExtractionResultJson, keepExisting: false);
        AddOptional(IdempotencyKeyName, update.IdempotencyKey, keepExisting: false);

        await dynamoDb.UpdateItemAsync(
            new UpdateItemRequest
            {
                TableName = options.LedgerTable,
                Key = Key(update.DocumentId),
                UpdateExpression = "SET " + string.Join(", ", assignments),
                ExpressionAttributeNames = names,
                ExpressionAttributeValues = values,
            },
            cancellationToken);

        void AddOptional(string attribute, string? value, bool keepExisting)
        {
            if (value is null)
            {
                return;
            }

            names[$"#{attribute}"] = attribute;
            values[$":{attribute}"] = Text(value);
            assignments.Add(keepExisting
                ? $"#{attribute} = if_not_exists(#{attribute}, :{attribute})"
                : $"#{attribute} = :{attribute}");
        }
    }

    public async Task<LedgerItem?> GetAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var response = await dynamoDb.GetItemAsync(
            new GetItemRequest { TableName = options.LedgerTable, Key = Key(documentId), ConsistentRead = true },
            cancellationToken);
        return response.Item is { Count: > 0 } item ? ToLedgerItem(item) : null;
    }

    public async Task<IReadOnlyDictionary<Guid, LedgerItem>> GetManyAsync(
        IReadOnlyCollection<Guid> documentIds, CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, LedgerItem>();

        // BatchGetItem takes at most 100 keys and may hand some back unprocessed.
        foreach (var chunk in documentIds.Distinct().Chunk(100))
        {
            var pending = new Dictionary<string, KeysAndAttributes>
            {
                [options.LedgerTable] = new() { Keys = [.. chunk.Select(Key)], ConsistentRead = true },
            };

            while (pending is { Count: > 0 })
            {
                var response = await dynamoDb.BatchGetItemAsync(new BatchGetItemRequest { RequestItems = pending }, cancellationToken);
                if (response.Responses is not null && response.Responses.TryGetValue(options.LedgerTable, out var items))
                {
                    foreach (var item in items)
                    {
                        var ledgerItem = ToLedgerItem(item);
                        found[ledgerItem.DocumentId] = ledgerItem;
                    }
                }

                pending = response.UnprocessedKeys;
            }
        }

        return found;
    }

    private static Dictionary<string, AttributeValue> Key(Guid documentId) =>
        new() { [DocumentId] = Text(documentId.ToString("D")) };

    internal static LedgerItem ToLedgerItem(Dictionary<string, AttributeValue> item) => new()
    {
        DocumentId = Guid.ParseExact(item[DocumentId].S, "D"),
        SubmissionId = Guid.ParseExact(item[SubmissionId].S, "D"),
        Status = LedgerStatusExtensions.ParseLedgerStatus(item[Status].S),
        Bucket = item.TryGetValue(Bucket, out var bucket) ? bucket.S : string.Empty,
        StorageKey = item.TryGetValue(StorageKey, out var storageKey) ? storageKey.S : string.Empty,
        UpdatedAt = Parse(item[UpdatedAt].S),
        Attempts = item.TryGetValue(Attempts, out var attempts) && attempts.L is { } list
            ? [.. list.Select(ToAttempt)]
            : [],
        ExtractionResultJson = item.TryGetValue(ExtractionResult, out var result) ? result.S : null,
        IdempotencyKey = item.TryGetValue(IdempotencyKeyName, out var key) ? key.S : null,
    };

    private static AttributeValue ToAttribute(LedgerAttempt attempt)
    {
        var map = new Dictionary<string, AttributeValue>
        {
            ["at"] = Text(Format(attempt.At)),
            ["stage"] = Text(attempt.Stage.ToString()),
            ["outcome"] = Text(attempt.Outcome.ToString()),
        };
        if (attempt.ReceiveCount is { } receiveCount)
        {
            map["receiveCount"] = new AttributeValue { N = receiveCount.ToString(CultureInfo.InvariantCulture) };
        }

        if (attempt.Error is not null)
        {
            map["error"] = Text(attempt.Error);
        }

        if (attempt.Note is not null)
        {
            map["note"] = Text(attempt.Note);
        }

        return new AttributeValue { M = map };
    }

    private static LedgerAttempt ToAttempt(AttributeValue value)
    {
        var map = value.M;
        return new LedgerAttempt(
            Parse(map["at"].S),
            Enum.Parse<ProcessingStage>(map["stage"].S),
            Enum.Parse<AttemptOutcome>(map["outcome"].S),
            map.TryGetValue("receiveCount", out var receiveCount) ? int.Parse(receiveCount.N, CultureInfo.InvariantCulture) : null,
            map.TryGetValue("error", out var error) ? error.S : null,
            map.TryGetValue("note", out var note) ? note.S : null);
    }

    private static AttributeValue Text(string value) => new() { S = value };

    private static AttributeValue List(List<AttributeValue> values) => new() { L = values, IsLSet = true };

    private static string Format(DateTimeOffset value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string value) =>
        DateTimeOffset.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
