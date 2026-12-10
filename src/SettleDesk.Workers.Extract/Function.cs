using System.Globalization;
using System.Text.Json;
using Amazon.Lambda.Core;
using Amazon.Lambda.SQSEvents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace SettleDesk.Workers.Extract;

/// <summary>
/// Lambda entry point for ingest-queue. Each SQS message carries an S3 event notification for
/// an object created under incoming/. Messages that fail are reported one by one
/// (ReportBatchItemFailures), so the rest of the batch is not redelivered.
/// Handler string: SettleDesk.Workers.Extract::SettleDesk.Workers.Extract.Function::HandleAsync
/// </summary>
public sealed partial class Function(IServiceProvider services)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ILogger<Function> _logger = services.GetRequiredService<ILogger<Function>>();

    /// <summary>Used by the Lambda runtime: builds the services once per execution environment.</summary>
    public Function()
        : this(Startup.BuildServices())
    {
    }

    public async Task<SQSBatchResponse> HandleAsync(SQSEvent sqsEvent, ILambdaContext context)
    {
        var failures = new List<SQSBatchResponse.BatchItemFailure>();
        foreach (var record in sqsEvent.Records ?? [])
        {
            // Stop a little before the Lambda timeout so the ledger write of a failure still fits.
            using var timeout = new CancellationTokenSource(Remaining(context));
            try
            {
                await ProcessAsync(record, timeout.Token);
            }
            catch (WorkInProgressException)
            {
                // Another delivery of the same message is being processed. Try again after the visibility timeout.
                LogInProgress(_logger, record.MessageId);
                failures.Add(new SQSBatchResponse.BatchItemFailure { ItemIdentifier = record.MessageId });
            }
#pragma warning disable CA1031 // Any failure of one message is reported to SQS; the batch goes on.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogMessageFailed(_logger, exception, record.MessageId);
                failures.Add(new SQSBatchResponse.BatchItemFailure { ItemIdentifier = record.MessageId });
            }
        }

        return new SQSBatchResponse { BatchItemFailures = failures };
    }

    private async Task ProcessAsync(SQSEvent.SQSMessage record, CancellationToken cancellationToken)
    {
        var notification = JsonSerializer.Deserialize<StorageEventNotification>(record.Body, JsonOptions);
        if (notification?.Records is not { Count: > 0 } storageRecords)
        {
            // S3 sends an s3:TestEvent message when the notification is configured. Nothing to do.
            LogSkipped(_logger, record.MessageId, notification?.Event ?? "no records");
            return;
        }

        var receiveCount = ReceiveCount(record);
        foreach (var storageRecord in storageRecords)
        {
            if (storageRecord.S3?.Bucket?.Name is not { } bucket || storageRecord.S3.Object?.Key is not { } encodedKey)
            {
                LogSkipped(_logger, record.MessageId, "record without bucket or key");
                continue;
            }

            // S3 URL-encodes the key in the notification and writes spaces as '+'.
            var objectKey = Uri.UnescapeDataString(encodedKey.Replace('+', ' '));
            var version = storageRecord.S3.Object.VersionId ?? storageRecord.S3.Object.ETag;

            await using var scope = services.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<ExtractDocumentHandler>();
            await handler.HandleAsync(new ExtractDocumentCommand(bucket, objectKey, version, receiveCount), cancellationToken);
        }
    }

    private static int ReceiveCount(SQSEvent.SQSMessage record) =>
        record.Attributes is not null
        && record.Attributes.TryGetValue("ApproximateReceiveCount", out var value)
        && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : 1;

    private static TimeSpan Remaining(ILambdaContext context)
    {
        var remaining = context.RemainingTime - TimeSpan.FromSeconds(2);
        return remaining > TimeSpan.FromSeconds(1) ? remaining : TimeSpan.FromSeconds(1);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {MessageId} failed and is reported back to the queue")]
    private static partial void LogMessageFailed(ILogger logger, Exception exception, string messageId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} is being processed by another delivery; it goes back to the queue")]
    private static partial void LogInProgress(ILogger logger, string messageId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Message {MessageId} skipped: {Reason}")]
    private static partial void LogSkipped(ILogger logger, string messageId, string reason);
}
