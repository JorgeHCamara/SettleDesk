using System.Globalization;
using System.Text.Json;
using Amazon.Lambda.Core;
using Amazon.Lambda.SQSEvents;
using Amazon.SQS.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Documents;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Workers.Extract;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The upload pipeline against LocalStack: real S3, SQS and DynamoDB adapters, the real S3
/// notification and redrive policy, and the extract Lambda's handler. The test stands in for
/// the Lambda event source mapping: it receives from ingest-queue, calls the handler, and
/// deletes only the messages the handler did not report as failed.
/// </summary>
[Collection(LocalStackCollection.Name)]
public sealed class LocalStackPipelineTests(LocalStackFixture localStack) : IAsyncDisposable
{
    private ServiceProvider? _services;

    private ServiceProvider Services => _services ??= BuildWorkerServices();

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }
    }

    private ServiceProvider BuildWorkerServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Aws:ServiceUrl"] = localStack.ServiceUrl,
                ["Aws:Region"] = LocalStackFixture.Region,
                ["Aws:DocumentsBucket"] = localStack.Bucket,
                ["Aws:LedgerTable"] = localStack.LedgerTable,
                ["Aws:IdempotencyTable"] = localStack.IdempotencyTable,
                ["Aws:MatchQueueName"] = localStack.MatchQueueName,
                ["Extraction:Provider"] = "Deterministic",
                ["Pipeline:MaxReceiveCount"] = LocalStackFixture.MaxReceiveCount.ToString(CultureInfo.InvariantCulture),
            })
            .Build();
        return Startup.BuildServices(configuration);
    }

    /// <summary>What POST /api/submissions does for one file: ledger item first, then the object.</summary>
    private async Task<Guid> UploadAsync(string sampleFile)
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        var store = Services.GetRequiredService<IDocumentStore>();

        (await Services.GetRequiredService<ILedger>().CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.Received,
                Bucket = store.Bucket,
                StorageKey = key,
                UpdatedAt = DateTimeOffset.UtcNow,
            },
            TestContext.Current.CancellationToken)).Should().BeTrue();

        using var content = new MemoryStream(Samples.Read(sampleFile));
        var stored = await store.SaveAsync(key, content, "application/pdf", TestContext.Current.CancellationToken);
        stored.ETag.Should().NotBeNullOrEmpty();
        return documentId;
    }

    /// <summary>
    /// Receives from ingest-queue and runs the handler until the queue stays empty.
    /// Returns how many times each document's message was delivered to the handler.
    /// </summary>
    private async Task<Dictionary<string, int>> DrainIngestQueueAsync()
    {
        var function = new Function(Services);
        var deliveries = new Dictionary<string, int>(StringComparer.Ordinal);
        var emptyReceives = 0;

        // A failed message comes back after the visibility timeout, so "empty" has to hold for longer than that.
        while (emptyReceives < LocalStackFixture.VisibilityTimeoutSeconds + 3)
        {
            var received = await localStack.Sqs.ReceiveMessageAsync(
                new ReceiveMessageRequest
                {
                    QueueUrl = localStack.IngestQueueUrl,
                    MaxNumberOfMessages = 10,
                    WaitTimeSeconds = 1,
                    MessageSystemAttributeNames = ["ApproximateReceiveCount"],
                },
                TestContext.Current.CancellationToken);

            if (received.Messages is not { Count: > 0 } messages)
            {
                emptyReceives++;
                continue;
            }

            emptyReceives = 0;
            var sqsEvent = new SQSEvent
            {
                Records = [.. messages.Select(m => new SQSEvent.SQSMessage
                {
                    MessageId = m.MessageId,
                    ReceiptHandle = m.ReceiptHandle,
                    Body = m.Body,
                    Attributes = m.Attributes,
                })],
            };
            foreach (var message in messages.Where(m => m.Body.Contains("\"Records\"", StringComparison.Ordinal)))
            {
                deliveries[message.MessageId] = deliveries.GetValueOrDefault(message.MessageId) + 1;
            }

            var response = await function.HandleAsync(sqsEvent, new TestLambdaContext());
            var failed = response.BatchItemFailures.Select(f => f.ItemIdentifier).ToHashSet(StringComparer.Ordinal);
            foreach (var message in messages.Where(m => !failed.Contains(m.MessageId)))
            {
                await localStack.Sqs.DeleteMessageAsync(localStack.IngestQueueUrl, message.ReceiptHandle, TestContext.Current.CancellationToken);
            }
        }

        return deliveries;
    }

    private async Task<List<Message>> ReceiveAllAsync(string queueUrl)
    {
        var all = new List<Message>();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var received = await localStack.Sqs.ReceiveMessageAsync(
                new ReceiveMessageRequest
                {
                    QueueUrl = queueUrl,
                    MaxNumberOfMessages = 10,
                    WaitTimeSeconds = 1,
                    MessageSystemAttributeNames = ["ApproximateReceiveCount"],
                },
                TestContext.Current.CancellationToken);
            foreach (var message in received.Messages ?? [])
            {
                all.Add(message);
                await localStack.Sqs.DeleteMessageAsync(queueUrl, message.ReceiptHandle, TestContext.Current.CancellationToken);
            }
        }

        return all;
    }

    [Fact]
    public async Task Happy_path_the_three_CTR_1042_documents_are_extracted_and_sent_to_matching()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ledger = Services.GetRequiredService<ILedger>();
        var billOfLading = await UploadAsync(Samples.BillOfLading);
        var invoice = await UploadAsync(Samples.CommercialInvoice);
        var packingList = await UploadAsync(Samples.PackingList);

        var deliveries = await DrainIngestQueueAsync();

        deliveries.Should().HaveCount(3).And.OnlyContain(d => d.Value == 1, "a document that extracts is delivered once");
        var items = await ledger.GetManyAsync([billOfLading, invoice, packingList], TestContext.Current.CancellationToken);
        items.Values.Should().HaveCount(3).And.OnlyContain(i => i.Status == LedgerStatus.Extracted && i.IdempotencyKey != null);
        items.Values.Should().OnlyContain(i =>
            i.Attempts.Count == 1 && i.Attempts[0].Stage == ProcessingStage.Extract
            && i.Attempts[0].Outcome == AttemptOutcome.Succeeded && i.Attempts[0].ReceiveCount == 1);

        var extracted = JsonSerializer.Deserialize<ExtractedDocument>(
            items[invoice].ExtractionResultJson!, ExtractDocumentHandler.ResultJsonOptions)!;
        extracted.DocumentReference.Should().Be("INV-8841");
        extracted.Currency.Should().Be("CAD");
        extracted.TotalAmount.Should().Be(288_000.00m);
        extracted.Quantity.Should().Be(400m);
        extracted.QuantityUnit.Should().Be("tonne");

        var matchMessages = (await ReceiveAllAsync(localStack.MatchQueueUrl))
            .Select(m => JsonSerializer.Deserialize<DocumentExtractedMessage>(m.Body, ExtractDocumentHandler.ResultJsonOptions)!)
            .ToList();
        matchMessages.Select(m => m.DocumentId).Should().BeEquivalentTo([billOfLading, invoice, packingList]);
        matchMessages.Should().OnlyContain(m => m.Bucket == localStack.Bucket && m.ObjectKey.StartsWith("incoming/"));
        (await ReceiveAllAsync(localStack.IngestDlqUrl)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_message_is_not_started_when_the_invocation_is_almost_over()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ledger = Services.GetRequiredService<ILedger>();
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        await ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.Received,
                Bucket = localStack.Bucket,
                StorageKey = key,
                UpdatedAt = DateTimeOffset.UtcNow,
            },
            TestContext.Current.CancellationToken);
        var sqsEvent = new SQSEvent
        {
            Records =
            [
                new SQSEvent.SQSMessage
                {
                    MessageId = "second-in-a-slow-batch",
                    Body = JsonSerializer.Serialize(new StorageEventNotification
                    {
                        Records =
                        [
                            new StorageEventRecord
                            {
                                EventName = "ObjectCreated:Put",
                                S3 = new StorageEventEntity
                                {
                                    Bucket = new StorageEventBucket { Name = localStack.Bucket },
                                    Object = new StorageEventObject { Key = Uri.EscapeDataString(key) },
                                },
                            },
                        ],
                    }),
                    Attributes = new Dictionary<string, string> { ["ApproximateReceiveCount"] = "1" },
                },
            ],
        };

        var response = await new Function(Services).HandleAsync(
            sqsEvent, new TestLambdaContext { RemainingTime = TimeSpan.FromSeconds(1.5) });

        response.BatchItemFailures.Should().ContainSingle().Which.ItemIdentifier.Should().Be("second-in-a-slow-batch");
        var item = await ledger.GetAsync(documentId, TestContext.Current.CancellationToken);
        item!.Status.Should().Be(LedgerStatus.Received, "a message that was not started leaves the document as it was");
        item.Attempts.Should().BeEmpty();
        item.IdempotencyKey.Should().BeNull("no claim was taken");
    }

    [Fact]
    public async Task DLQ_path_the_corrupt_document_reaches_ingest_dlq_after_exactly_three_receives()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ledger = Services.GetRequiredService<ILedger>();
        var corrupt = await UploadAsync(Samples.Corrupt);

        var deliveries = await DrainIngestQueueAsync();

        deliveries.Should().ContainSingle().Which.Value.Should().Be(LocalStackFixture.MaxReceiveCount);

        var item = (await ledger.GetAsync(corrupt, TestContext.Current.CancellationToken))!;
        item.Status.Should().Be(LedgerStatus.NeedsAttention);
        item.ExtractionResultJson.Should().BeNull();
        item.Attempts.Should().HaveCount(3).And.OnlyContain(a =>
            a.Stage == ProcessingStage.Extract
            && a.Outcome == AttemptOutcome.Failed
            && a.Error == "DocumentUnreadableException: The file is not a readable PDF.");
        item.Attempts.Select(a => a.ReceiveCount).Should().Equal(1, 2, 3);

        var deadLetters = await ReceiveAllAsync(localStack.IngestDlqUrl);
        var deadLetter = deadLetters.Should().ContainSingle().Subject;
        var notification = JsonSerializer.Deserialize<StorageEventNotification>(deadLetter.Body)!;
        notification.Records![0].S3!.Object!.Key.Should().EndWith($"{corrupt:D}.pdf");
        (await ReceiveAllAsync(localStack.MatchQueueUrl)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_ledger_keeps_every_attempt_when_two_writers_update_the_same_item()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ledger = Services.GetRequiredService<ILedger>();
        var documentId = Guid.CreateVersion7();
        var submissionId = Guid.CreateVersion7();
        var at = new DateTimeOffset(2026, 12, 9, 14, 0, 0, TimeSpan.Zero);

        // No CreateAsync first: an update has to create the item when it is missing.
        await Task.WhenAll(Enumerable.Range(1, 10).Select(receiveCount => ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Bucket = localStack.Bucket,
                StorageKey = Document.BuildStorageKey(submissionId, documentId),
                Attempt = new LedgerAttempt(at.AddSeconds(receiveCount), ProcessingStage.Extract, AttemptOutcome.Failed, receiveCount, "boom"),
            },
            TestContext.Current.CancellationToken)));

        var item = (await ledger.GetAsync(documentId, TestContext.Current.CancellationToken))!;
        item.Status.Should().Be(LedgerStatus.Received, "an update without a status leaves a new item RECEIVED");
        item.SubmissionId.Should().Be(submissionId);
        item.Bucket.Should().Be(localStack.Bucket);
        item.Attempts.Select(a => a.ReceiveCount).Should().BeEquivalentTo(Enumerable.Range(1, 10).Cast<int?>());
        item.Attempts.Should().OnlyContain(a => a.Error == "boom");

        (await ledger.CreateAsync(item, TestContext.Current.CancellationToken)).Should().BeFalse("the item already exists");
        (await ledger.GetAsync(Guid.CreateVersion7(), TestContext.Current.CancellationToken)).Should().BeNull();
    }

    private sealed class TestLambdaContext : ILambdaContext
    {
        public string AwsRequestId => "test-request";

        public IClientContext ClientContext => null!;

        public string FunctionName => "settledesk-extract";

        public string FunctionVersion => "$LATEST";

        public ICognitoIdentity Identity => null!;

        public string InvokedFunctionArn => "arn:aws:lambda:ca-central-1:000000000000:function:settledesk-extract";

        public ILambdaLogger Logger => null!;

        public string LogGroupName => "/aws/lambda/settledesk-extract";

        public string LogStreamName => "test";

        public int MemoryLimitInMB => 512;

        public TimeSpan RemainingTime { get; init; } = TimeSpan.FromSeconds(30);
    }
}
