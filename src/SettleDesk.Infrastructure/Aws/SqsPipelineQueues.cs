using System.Collections.Concurrent;
using System.Globalization;
using Amazon.SQS;
using Amazon.SQS.Model;
using SettleDesk.Application.Operations;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>Operator access to the two pipeline queues and their dead-letter queues.</summary>
internal sealed class SqsPipelineQueues(IAmazonSQS sqs, AwsOptions options) : IPipelineQueues
{
    private const string SentTimestamp = "SentTimestamp";

    private readonly ConcurrentDictionary<string, string> _urls = new(StringComparer.Ordinal);

    public string NameOf(PipelineQueue queue) =>
        queue == PipelineQueue.Ingest ? options.IngestQueueName : options.MatchQueueName;

    public string DeadLetterNameOf(PipelineQueue queue) =>
        queue == PipelineQueue.Ingest ? options.IngestDeadLetterQueueName : options.MatchDeadLetterQueueName;

    public async Task<IReadOnlyList<DeadLetter>> ReceiveDeadLettersAsync(
        PipelineQueue queue, TimeSpan visibility, int maxMessages, CancellationToken cancellationToken)
    {
        var url = await UrlAsync(DeadLetterNameOf(queue), cancellationToken);
        var letters = new List<DeadLetter>();

        // A receive returns at most ten messages and may return fewer than there are. Two empty
        // answers in a row are taken as the end.
        var empty = 0;
        while (letters.Count < maxMessages && empty < 2)
        {
            var response = await sqs.ReceiveMessageAsync(
                new ReceiveMessageRequest
                {
                    QueueUrl = url,
                    MaxNumberOfMessages = Math.Min(10, maxMessages - letters.Count),
                    VisibilityTimeout = (int)Math.Ceiling(visibility.TotalSeconds),
                    WaitTimeSeconds = 0,
                    MessageSystemAttributeNames = [SentTimestamp],
                },
                cancellationToken);

            if (response.Messages is not { Count: > 0 } messages)
            {
                empty++;
                continue;
            }

            empty = 0;
            letters.AddRange(messages.Select(message => new DeadLetter(
                message.MessageId,
                message.ReceiptHandle,
                message.Body,
                message.Attributes is not null
                && message.Attributes.TryGetValue(SentTimestamp, out var sent)
                && long.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                    : null)));
        }

        return letters;
    }

    public async Task DeleteDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken) =>
        await sqs.DeleteMessageAsync(await UrlAsync(DeadLetterNameOf(queue), cancellationToken), receiptHandle, cancellationToken);

    public async Task ReleaseDeadLetterAsync(PipelineQueue queue, string receiptHandle, CancellationToken cancellationToken) =>
        await sqs.ChangeMessageVisibilityAsync(
            await UrlAsync(DeadLetterNameOf(queue), cancellationToken), receiptHandle, 0, cancellationToken);

    public async Task SendAsync(PipelineQueue queue, string body, CancellationToken cancellationToken) =>
        await sqs.SendMessageAsync(
            new SendMessageRequest { QueueUrl = await UrlAsync(NameOf(queue), cancellationToken), MessageBody = body },
            cancellationToken);

    private async Task<string> UrlAsync(string name, CancellationToken cancellationToken)
    {
        if (!_urls.TryGetValue(name, out var url))
        {
            url = (await sqs.GetQueueUrlAsync(name, cancellationToken)).QueueUrl;
            _urls[name] = url;
        }

        return url;
    }
}
