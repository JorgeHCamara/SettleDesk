using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// Scans the ledger for its status counts. A scan reads every item, which is fine for a desk
/// with thousands of documents and wrong for millions; see ADR-0033 for what would replace it.
/// </summary>
internal sealed class DynamoDbLedgerStatistics(IAmazonDynamoDB dynamoDb, AwsOptions options) : ILedgerStatistics, ILedgerScan
{
    public async Task<LedgerStatistics> GetAsync(CancellationToken cancellationToken) =>
        LedgerStatistics.From(await ListAsync(cancellationToken));

    public async Task<IReadOnlyList<LedgerItem>> ListAsync(CancellationToken cancellationToken)
    {
        var items = new List<LedgerItem>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var response = await dynamoDb.ScanAsync(
                new ScanRequest
                {
                    TableName = options.LedgerTable,
                    ProjectionExpression = "documentId, submissionId, #status, updatedAt, attempts",
                    ExpressionAttributeNames = new Dictionary<string, string> { ["#status"] = "status" },
                    ExclusiveStartKey = startKey,
                },
                cancellationToken);
            items.AddRange((response.Items ?? []).Select(DynamoDbLedger.ToLedgerItem));
            startKey = response.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (startKey is not null);

        return items;
    }
}
