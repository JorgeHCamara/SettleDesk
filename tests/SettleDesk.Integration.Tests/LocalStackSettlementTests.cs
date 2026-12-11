using System.Globalization;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;
using Amazon.Lambda.SQSEvents;
using Amazon.SQS.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;
using SettleDesk.Infrastructure.Persistence.Seed;
using SettleDesk.Testing;
using SettleDesk.Workers.Match;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// Idempotency against LocalStack: the DynamoDB idempotency store on its own, and the match
/// Lambda's handler fed from the real match-queue with SQL Server behind it. As in
/// <see cref="LocalStackPipelineTests"/>, the test stands in for the event source mapping.
/// </summary>
[Collection(LocalStackCollection.Name)]
public sealed class LocalStackSettlementTests(LocalStackFixture localStack)
{
    // Never connected to: the tests that use it only touch DynamoDB.
    private const string UnusedDatabase = "Server=unused.invalid;Database=unused;Integrated Security=false;User Id=unused;Password=unused;";

    private ServiceProvider MatchWorker(string connectionString, TimeProvider? time = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Aws:ServiceUrl"] = localStack.ServiceUrl,
            ["Aws:Region"] = LocalStackFixture.Region,
            ["Aws:DocumentsBucket"] = localStack.Bucket,
            ["Aws:LedgerTable"] = localStack.LedgerTable,
            ["Aws:IdempotencyTable"] = localStack.IdempotencyTable,
            ["Aws:MatchQueueName"] = localStack.MatchQueueName,
            ["Aws:MatchDeadLetterQueueName"] = localStack.MatchDeadLetterQueueName,
            ["Aws:IngestQueueName"] = localStack.IngestQueueName,
            ["Aws:IngestDeadLetterQueueName"] = localStack.IngestDeadLetterQueueName,
            ["Pipeline:MaxReceiveCount"] = LocalStackFixture.MaxReceiveCount.ToString(CultureInfo.InvariantCulture),
            ["Database:Provider"] = "SqlServer",
            ["Database:ConnectionString"] = connectionString,
        };
        var services = new ServiceCollection();
        Startup.AddMatchWorker(services, new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        if (time is not null)
        {
            services.RemoveAll<TimeProvider>().AddSingleton(time);
        }

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task A_claim_is_held_then_completed_and_only_a_failed_claim_can_be_taken_again()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ct = TestContext.Current.CancellationToken;
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 11, 18, 15, 0, 0, TimeSpan.Zero));
        await using var services = MatchWorker(UnusedDatabase, time);
        var store = services.GetRequiredService<IIdempotencyStore>();
        var documentId = Guid.CreateVersion7();
        var key = IdempotencyKey.Compute(localStack.Bucket, $"incoming/{Guid.CreateVersion7():D}/{documentId:D}.pdf", "etag-1", ProcessingStage.Match);

        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(IdempotencyClaim.Acquired);
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(IdempotencyClaim.InProgress);

        await store.ReleaseAsync(key, ct);
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(IdempotencyClaim.Acquired, "a failed attempt gives the claim back");

        time.Advance(TimeSpan.FromSeconds(61));
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(
            IdempotencyClaim.Acquired, "a worker that died holding the claim loses it when the lease runs out");

        await store.CompleteAsync(key, ct);
        var completedAt = time.GetUtcNow();
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(IdempotencyClaim.AlreadyCompleted);
        await store.ReleaseAsync(key, ct);
        time.Advance(TimeSpan.FromHours(1));
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(
            IdempotencyClaim.AlreadyCompleted, "a completed record has no lease and cannot be released");

        var item = (await localStack.DynamoDb.GetItemAsync(
            new GetItemRequest
            {
                TableName = localStack.IdempotencyTable,
                Key = new Dictionary<string, AttributeValue> { ["idempotencyKey"] = new() { S = key } },
                ConsistentRead = true,
            },
            ct)).Item;
        item["status"].S.Should().Be("COMPLETED");
        item["stage"].S.Should().Be("Match");
        item["documentId"].S.Should().Be(documentId.ToString("D"));
        item.Should().NotContainKey("leaseExpiresAt");
        long.Parse(item["expiresAt"].N, CultureInfo.InvariantCulture).Should().Be(
            completedAt.AddDays(7).ToUnixTimeSeconds(), "the TTL attribute is seven days after completion, in epoch seconds");

        time.Advance(TimeSpan.FromDays(8));
        (await store.TryBeginAsync(key, ProcessingStage.Match, documentId, ct)).Should().Be(
            IdempotencyClaim.Acquired, "an expired record counts as gone even before DynamoDB deletes it");
    }

    [Fact]
    public async Task Eight_claims_at_once_give_the_work_to_one()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        await using var services = MatchWorker(UnusedDatabase);
        var store = services.GetRequiredService<IIdempotencyStore>();
        var key = IdempotencyKey.Compute(localStack.Bucket, $"incoming/race/{Guid.CreateVersion7():D}.pdf", "etag-1", ProcessingStage.Extract);

        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(
            () => store.TryBeginAsync(key, ProcessingStage.Extract, Guid.CreateVersion7(), TestContext.Current.CancellationToken))));

        claims.Count(c => c == IdempotencyClaim.Acquired).Should().Be(1);
        claims.Count(c => c == IdempotencyClaim.InProgress).Should().Be(7);
    }

    [Fact]
    public async Task The_same_SQS_message_twice_creates_exactly_one_invoice_and_counts_one_rejection()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ct = TestContext.Current.CancellationToken;
        await using var sql = new SqlServerFixture();
        await sql.InitializeAsync();
        await using var services = MatchWorker(sql.ConnectionString);
        using var rejections = new RejectionCounter();

        // The state the extract stage leaves behind: a document row and an EXTRACTED ledger item.
        var submission = new Submission(
            Guid.CreateVersion7(), new Guid("05e75000-0000-4000-8000-000000000002"), "CTR-1042", DateTimeOffset.UtcNow);
        var document = submission.AddDocument(Guid.CreateVersion7(), Samples.CommercialInvoice, "application/pdf", 1024);
        await using (var db = sql.CreateContext())
        {
            db.Submissions.Add(submission);
            await db.SaveChangesAsync(ct);
        }

        var extracted = DeterministicDocumentExtractor.Parse(SampleText.CommercialInvoice);
        var ledger = services.GetRequiredService<ILedger>();
        (await ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = document.Id,
                SubmissionId = submission.Id,
                Status = LedgerStatus.Received,
                Bucket = localStack.Bucket,
                StorageKey = document.StorageKey,
                UpdatedAt = DateTimeOffset.UtcNow,
            },
            ct)).Should().BeTrue();
        await ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = document.Id,
                SubmissionId = submission.Id,
                NewStatus = LedgerStatus.Extracted,
                ExtractionResultJson = JsonSerializer.Serialize(extracted, ExtractDocumentHandler.ResultJsonOptions),
                Attempt = new LedgerAttempt(DateTimeOffset.UtcNow, ProcessingStage.Extract, AttemptOutcome.Succeeded, 1),
            },
            ct);

        var body = JsonSerializer.Serialize(
            new DocumentExtractedMessage(document.Id, submission.Id, localStack.Bucket, document.StorageKey, "etag-1", DateTimeOffset.UtcNow),
            ExtractDocumentHandler.ResultJsonOptions);
        await localStack.Sqs.SendMessageAsync(localStack.MatchQueueUrl, body, ct);
        await localStack.Sqs.SendMessageAsync(localStack.MatchQueueUrl, body, ct);

        var acknowledged = await DrainMatchQueueAsync(services);

        acknowledged.Should().Be(2, "both copies were delivered and both were reported as handled");
        await using (var db = sql.CreateContext())
        {
            var invoice = await db.Invoices.AsNoTracking().Include(i => i.Discrepancies).SingleAsync(ct);
            invoice.Should().BeEquivalentTo(new
            {
                Reference = "INV-8841",
                ContractId = SeedData.Ctr1042Id,
                DocumentId = document.Id,
                Amount = 288_000.00m,
                Currency = "CAD",
                Quantity = 400m,
                Status = InvoiceStatus.Matched,
            });
            invoice.Discrepancies.Should().BeEmpty();
            (await db.AuditEntries.CountAsync(ct)).Should().Be(1);
        }

        rejections.Count(ProcessingStage.Match).Should().Be(1);
        var item = (await ledger.GetAsync(document.Id, ct))!;
        item.Status.Should().Be(LedgerStatus.Completed);
        item.Attempts.Where(a => a.Stage == ProcessingStage.Match).Should().ContainSingle("the duplicate writes no attempt")
            .Which.Outcome.Should().Be(AttemptOutcome.Succeeded);
        (await localStack.Sqs.ReceiveMessageAsync(
            new ReceiveMessageRequest { QueueUrl = localStack.MatchDlqUrl, WaitTimeSeconds = 1 }, ct)).Messages.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task Redrive_clicked_twice_does_not_duplicate_anything()
    {
        Assert.SkipWhen(localStack.SkipReason is not null, localStack.SkipReason ?? string.Empty);
        var ct = TestContext.Current.CancellationToken;
        await using var sql = new SqlServerFixture();
        await sql.InitializeAsync();
        await using var services = MatchWorker(sql.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var actions = scope.ServiceProvider.GetRequiredService<OperatorActions>();

        // A document whose matching failed three times: NEEDS_ATTENTION, its message in match-dlq.
        var submission = new Submission(
            Guid.CreateVersion7(), new Guid("05e75000-0000-4000-8000-000000000002"), "CTR-1042", DateTimeOffset.UtcNow);
        var document = submission.AddDocument(Guid.CreateVersion7(), Samples.CommercialInvoice, "application/pdf", 1024);
        await using (var db = sql.CreateContext())
        {
            db.Submissions.Add(submission);
            await db.SaveChangesAsync(ct);
        }

        var ledger = services.GetRequiredService<ILedger>();
        await ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = document.Id,
                SubmissionId = submission.Id,
                Status = LedgerStatus.Received,
                Bucket = localStack.Bucket,
                StorageKey = document.StorageKey,
                UpdatedAt = DateTimeOffset.UtcNow,
            },
            ct);
        await ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = document.Id,
                SubmissionId = submission.Id,
                NewStatus = LedgerStatus.Extracted,
                ExtractionResultJson = JsonSerializer.Serialize(
                    DeterministicDocumentExtractor.Parse(SampleText.CommercialInvoice), ExtractDocumentHandler.ResultJsonOptions),
                Attempt = new LedgerAttempt(DateTimeOffset.UtcNow, ProcessingStage.Extract, AttemptOutcome.Succeeded, 1),
            },
            ct);
        await ledger.RecordAttemptAsync(
            new LedgerUpdate
            {
                DocumentId = document.Id,
                SubmissionId = submission.Id,
                NewStatus = LedgerStatus.NeedsAttention,
                Attempt = new LedgerAttempt(DateTimeOffset.UtcNow, ProcessingStage.Match, AttemptOutcome.Failed, 3, "Timeout"),
            },
            ct);
        var body = JsonSerializer.Serialize(
            new DocumentExtractedMessage(document.Id, submission.Id, localStack.Bucket, document.StorageKey, "etag-redrive", DateTimeOffset.UtcNow),
            ExtractDocumentHandler.ResultJsonOptions);
        await localStack.Sqs.SendMessageAsync(localStack.MatchDlqUrl, body, ct);

        (await actions.BrowseAsync(PipelineQueue.Match, ct)).Should().ContainSingle(l => l.DocumentId == document.Id)
            .Which.Should().BeEquivalentTo(new { LedgerStatus = "NEEDS_ATTENTION", LastError = "Timeout" });

        // The first click, the same click again (same run id), and an impatient third with a new run id
        // after the message has turned up in the dead-letter queue once more.
        var runId = Guid.CreateVersion7();
        var first = await actions.RedriveAsync(PipelineQueue.Match, runId, "Ana", ct);
        var repeat = await actions.RedriveAsync(PipelineQueue.Match, runId, "Ana", ct);
        await localStack.Sqs.SendMessageAsync(localStack.MatchDlqUrl, body, ct);
        var third = await actions.RedriveAsync(PipelineQueue.Match, Guid.CreateVersion7(), "Ana", ct);

        first.Should().BeEquivalentTo(new { Moved = 1, AlreadyRun = false });
        repeat.Should().BeEquivalentTo(new { Moved = 0, AlreadyRun = true });
        third.Should().BeEquivalentTo(new { Moved = 1, AlreadyRun = false });

        var acknowledged = await DrainMatchQueueAsync(services);

        acknowledged.Should().Be(2, "both copies reached the worker and both were handled");
        await using (var db = sql.CreateContext())
        {
            (await db.Invoices.AsNoTracking().SingleAsync(ct)).Reference.Should().Be("INV-8841", "two redrives still make one invoice");
            (await db.AuditEntries.CountAsync(ct)).Should().Be(1);
        }

        var item = (await ledger.GetAsync(document.Id, ct))!;
        item.Status.Should().Be(LedgerStatus.Completed);
        item.Attempts.Where(a => a.Stage == ProcessingStage.Redrive).Should().HaveCount(2, "the ledger records every redrive that moved the message")
            .And.OnlyContain(a => a.Note != null && a.Note.Contains("by Ana", StringComparison.Ordinal));
        item.Attempts.Count(a => a is { Stage: ProcessingStage.Match, Outcome: AttemptOutcome.Succeeded }).Should().Be(1);
        (await actions.BrowseAsync(PipelineQueue.Match, ct)).Should().BeEmpty();
    }

    /// <summary>Receives from match-queue and runs the handler until the queue stays empty. Returns the messages acknowledged.</summary>
    private async Task<int> DrainMatchQueueAsync(ServiceProvider services)
    {
        var function = new Function(services);
        var acknowledged = 0;
        var emptyReceives = 0;
        while (emptyReceives < LocalStackFixture.VisibilityTimeoutSeconds + 3)
        {
            var received = await localStack.Sqs.ReceiveMessageAsync(
                new ReceiveMessageRequest
                {
                    QueueUrl = localStack.MatchQueueUrl,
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
            var response = await function.HandleAsync(
                new SQSEvent
                {
                    Records = [.. messages.Select(m => new SQSEvent.SQSMessage
                    {
                        MessageId = m.MessageId,
                        ReceiptHandle = m.ReceiptHandle,
                        Body = m.Body,
                        Attributes = m.Attributes,
                    })],
                },
                new FakeLambdaContext("settledesk-match"));
            var failed = response.BatchItemFailures.Select(f => f.ItemIdentifier).ToHashSet(StringComparer.Ordinal);
            foreach (var message in messages.Where(m => !failed.Contains(m.MessageId)))
            {
                await localStack.Sqs.DeleteMessageAsync(localStack.MatchQueueUrl, message.ReceiptHandle, TestContext.Current.CancellationToken);
                acknowledged++;
            }
        }

        return acknowledged;
    }
}
