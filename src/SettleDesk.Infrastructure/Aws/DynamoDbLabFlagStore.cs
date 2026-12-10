using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using SettleDesk.Application.Lab;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>
/// The practice-failure flags as one DynamoDB item, so the API container and the Lambda
/// functions see the same switches. A missing item or table means every flag is off.
/// </summary>
internal sealed class DynamoDbLabFlagStore(IAmazonDynamoDB dynamoDb, AwsOptions options) : ILabFlagStore
{
    private const string Key = "flagSet";
    private const string Current = "current";
    private const string ExtractDelaySeconds = "extractDelaySeconds";
    private const string SlowSqlMilliseconds = "slowSqlMilliseconds";
    private const string ApiFault = "apiFault";

    public async Task<LabFlags> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var response = await dynamoDb.GetItemAsync(
                new GetItemRequest
                {
                    TableName = options.LabTable,
                    Key = new Dictionary<string, AttributeValue> { [Key] = new() { S = Current } },
                },
                cancellationToken);

            return response.Item is { Count: > 0 } item
                ? new LabFlags
                {
                    ExtractDelaySeconds = Number(item, ExtractDelaySeconds),
                    SlowSqlMilliseconds = Number(item, SlowSqlMilliseconds),
                    ApiFault = item.TryGetValue(ApiFault, out var fault) && fault.BOOL == true,
                }
                : LabFlags.Off;
        }
        catch (ResourceNotFoundException)
        {
            return LabFlags.Off;
        }
    }

    public Task SetAsync(LabFlags flags, CancellationToken cancellationToken) =>
        dynamoDb.PutItemAsync(
            new PutItemRequest
            {
                TableName = options.LabTable,
                Item = new Dictionary<string, AttributeValue>
                {
                    [Key] = new() { S = Current },
                    [ExtractDelaySeconds] = new() { N = flags.ExtractDelaySeconds.ToString(CultureInfo.InvariantCulture) },
                    [SlowSqlMilliseconds] = new() { N = flags.SlowSqlMilliseconds.ToString(CultureInfo.InvariantCulture) },
                    [ApiFault] = new() { BOOL = flags.ApiFault },
                },
            },
            cancellationToken);

    private static int Number(Dictionary<string, AttributeValue> item, string name) =>
        item.TryGetValue(name, out var value)
        && int.TryParse(value.N, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : 0;
}
