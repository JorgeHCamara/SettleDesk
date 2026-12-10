using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;

namespace SettleDesk.Infrastructure.Aws;

/// <summary>Sends extraction results to match-queue. The queue URL is looked up once, by name.</summary>
internal sealed class SqsExtractionPublisher(IAmazonSQS sqs, AwsOptions options) : IExtractionPublisher, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _lookup = new(1, 1);
    private string? _queueUrl;

    public async Task PublishAsync(DocumentExtractedMessage message, CancellationToken cancellationToken)
    {
        await sqs.SendMessageAsync(
            new SendMessageRequest
            {
                QueueUrl = await GetQueueUrlAsync(cancellationToken),
                MessageBody = JsonSerializer.Serialize(message, JsonOptions),
            },
            cancellationToken);
    }

    public void Dispose() => _lookup.Dispose();

    private async Task<string> GetQueueUrlAsync(CancellationToken cancellationToken)
    {
        if (_queueUrl is not null)
        {
            return _queueUrl;
        }

        await _lookup.WaitAsync(cancellationToken);
        try
        {
            _queueUrl ??= (await sqs.GetQueueUrlAsync(options.MatchQueueName, cancellationToken)).QueueUrl;
            return _queueUrl;
        }
        finally
        {
            _lookup.Release();
        }
    }
}
