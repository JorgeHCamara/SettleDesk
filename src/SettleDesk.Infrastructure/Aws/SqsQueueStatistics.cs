using System.Collections.Concurrent;
using System.Globalization;
using Amazon.SQS;
using Amazon.SQS.Model;
using SettleDesk.Application.Operations;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>Reads the approximate message counts of the four pipeline queues. It never receives a message.</summary>
internal sealed class SqsQueueStatistics(IAmazonSQS sqs, AwsOptions options) : IQueueStatistics
{
    private const string Visible = "ApproximateNumberOfMessages";
    private const string NotVisible = "ApproximateNumberOfMessagesNotVisible";

    private readonly ConcurrentDictionary<string, string> _urls = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<QueueDepth>> GetAsync(CancellationToken cancellationToken)
    {
        (string Name, bool IsDeadLetter)[] queues =
        [
            (options.IngestQueueName, false),
            (options.IngestDeadLetterQueueName, true),
            (options.MatchQueueName, false),
            (options.MatchDeadLetterQueueName, true),
        ];

        var depths = new List<QueueDepth>(queues.Length);
        foreach (var (name, isDeadLetter) in queues)
        {
            if (!_urls.TryGetValue(name, out var url))
            {
                url = (await sqs.GetQueueUrlAsync(name, cancellationToken)).QueueUrl;
                _urls[name] = url;
            }

            var response = await sqs.GetQueueAttributesAsync(
                new GetQueueAttributesRequest { QueueUrl = url, AttributeNames = [Visible, NotVisible] }, cancellationToken);
            depths.Add(new QueueDepth(name, isDeadLetter, Read(response, Visible), Read(response, NotVisible)));
        }

        return depths;
    }

    private static long Read(GetQueueAttributesResponse response, string attribute) =>
        response.Attributes is not null
        && response.Attributes.TryGetValue(attribute, out var value)
        && long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : 0;
}
