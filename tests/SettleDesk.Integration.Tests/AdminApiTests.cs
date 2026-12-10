using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Api.Auth;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Auth;
using SettleDesk.Contracts.Messages;
using SettleDesk.Contracts.Operations;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Testing;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The operator endpoints under /api/admin and the practice failure "bad deploy", through the
/// real API with SQL Server. The queues, the ledger and object storage are in memory; their
/// AWS adapters are covered by <see cref="LocalStackSettlementTests"/>.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Operator = "ana@settledesk.test";
    private const string Analyst = "marcus@settledesk.test";

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly InMemoryIdempotencyStore _idempotency = new();
    private readonly InMemoryPipelineQueues _queues = new();
    private readonly SwitchableLabFlags _lab = new();
    private readonly Dictionary<string, string> _tokens = [];
    private WebApplicationFactory<JwtOptions> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var connectionString = await sql.CreateDatabaseAsync($"SettleDeskAdmin_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<JwtOptions>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("Database:ConnectionString", connectionString);
            builder.UseSetting("Lab:Enabled", "true");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILedger>().AddSingleton<ILedger>(_ledger);
                services.RemoveAll<IDocumentStore>().AddSingleton<IDocumentStore>(_store);
                services.RemoveAll<IIdempotencyStore>().AddSingleton<IIdempotencyStore>(_idempotency);
                services.RemoveAll<IPipelineQueues>().AddSingleton<IPipelineQueues>(_queues);
                services.RemoveAll<ILabFlags>().AddSingleton<ILabFlags>(_lab);
            });
        });
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string? email, object? body = null, Guid? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString("D"));
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (email is not null)
        {
            if (!_tokens.TryGetValue(email, out var token))
            {
                using var login = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, SqlServerFixture.SeedPassword), Ct);
                login.StatusCode.Should().Be(HttpStatusCode.OK);
                token = (await login.Content.ReadFromJsonAsync<LoginResponse>(Ct))!.AccessToken;
                _tokens[email] = token;
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request, Ct);
    }

    /// <summary>A corrupt PDF that failed extraction three times: NEEDS_ATTENTION, its notification in ingest-dlq.</summary>
    private async Task<Guid> DeadLetterAsync()
    {
        var submissionId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var key = Document.BuildStorageKey(submissionId, documentId);
        _store.Put(key, "corrupt"u8.ToArray());
        await _ledger.CreateAsync(
            new LedgerItem
            {
                DocumentId = documentId,
                SubmissionId = submissionId,
                Status = LedgerStatus.NeedsAttention,
                Bucket = _store.Bucket,
                StorageKey = key,
                UpdatedAt = DateTimeOffset.UtcNow,
                Attempts = [new LedgerAttempt(DateTimeOffset.UtcNow, ProcessingStage.Extract, AttemptOutcome.Failed, 3, "The file is not a readable PDF.")],
            },
            Ct);
        _queues.AddDeadLetter(PipelineQueue.Ingest, JsonSerializer.Serialize(new StorageEventNotification
        {
            Records =
            [
                new StorageEventRecord
                {
                    EventName = "ObjectCreated:Put",
                    S3 = new StorageEventEntity
                    {
                        Bucket = new StorageEventBucket { Name = _store.Bucket },
                        Object = new StorageEventObject { Key = Uri.EscapeDataString(key) },
                    },
                },
            ],
        }));
        return documentId;
    }

    [Theory]
    [InlineData("GET", "/api/admin/queues")]
    [InlineData("GET", "/api/admin/dead-letters/ingest")]
    [InlineData("POST", "/api/admin/dead-letters/ingest/redrive")]
    [InlineData("GET", "/api/admin/documents/d0c5e7a1-0000-4000-8000-000000000001")]
    [InlineData("POST", "/api/admin/documents/d0c5e7a1-0000-4000-8000-000000000001/rerun")]
    [InlineData("POST", "/api/admin/documents/d0c5e7a1-0000-4000-8000-000000000001/quarantine")]
    public async Task Admin_routes_are_for_the_operator_only(string method, string url)
    {
        using var anonymous = await SendAsync(new HttpMethod(method), url, null);
        using var analyst = await SendAsync(new HttpMethod(method), url, Analyst);

        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        analyst.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_operator_sees_the_dead_letter_with_its_ledger_state()
    {
        var documentId = await DeadLetterAsync();

        using var response = await SendAsync(HttpMethod.Get, "/api/admin/dead-letters/ingest", Operator);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var letters = await response.Content.ReadFromJsonAsync<List<DeadLetterDto>>(Ct);
        letters.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Queue = "ingest-dlq",
            DocumentId = documentId,
            LedgerStatus = "NEEDS_ATTENTION",
            LastError = "The file is not a readable PDF.",
        });
        using var unknown = await SendAsync(HttpMethod.Get, "/api/admin/dead-letters/billing", Operator);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Redrive_needs_the_confirmation_word_and_an_idempotency_key()
    {
        await DeadLetterAsync();

        using var noWord = await SendAsync(
            HttpMethod.Post, "/api/admin/dead-letters/ingest/redrive", Operator, new RedriveRequest("yes"), Guid.CreateVersion7());
        using var noRun = await SendAsync(
            HttpMethod.Post, "/api/admin/dead-letters/ingest/redrive", Operator, new RedriveRequest("REDRIVE"));

        noWord.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        noRun.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(1);
        _queues.Sent[PipelineQueue.Ingest].Should().BeEmpty();
    }

    [Fact]
    public async Task Redrive_posted_twice_with_the_same_run_id_moves_the_message_once()
    {
        var documentId = await DeadLetterAsync();
        var request = new RedriveRequest("REDRIVE");
        var runId = Guid.CreateVersion7();

        using var first = await SendAsync(HttpMethod.Post, "/api/admin/dead-letters/ingest/redrive", Operator, request, runId);
        using var second = await SendAsync(HttpMethod.Post, "/api/admin/dead-letters/ingest/redrive", Operator, request, runId);

        (await first.Content.ReadFromJsonAsync<RedriveResultDto>(Ct)).Should().BeEquivalentTo(new { Moved = 1, AlreadyRun = false });
        (await second.Content.ReadFromJsonAsync<RedriveResultDto>(Ct)).Should().BeEquivalentTo(new { Moved = 0, AlreadyRun = true });
        _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle();

        using var view = await SendAsync(HttpMethod.Get, $"/api/admin/documents/{documentId:D}", Operator);
        var document = await view.Content.ReadFromJsonAsync<LedgerDocumentDto>(Ct);
        document!.Status.Should().Be("RECEIVED");
        document.Attempts.Should().ContainSingle(a => a.Stage == "Redrive")
            .Which.Note.Should().Contain("by Ana", "the ledger says who redrove");
    }

    [Fact]
    public async Task Rerun_needs_an_idempotency_key()
    {
        var documentId = await DeadLetterAsync();
        var url = $"/api/admin/documents/{documentId:D}/rerun";

        using var noKey = await SendAsync(HttpMethod.Post, url, Operator);
        using var emptyKey = await SendAsync(HttpMethod.Post, url, Operator, idempotencyKey: Guid.Empty);

        noKey.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        emptyKey.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _queues.Sent[PipelineQueue.Ingest].Should().BeEmpty();
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(1);
        _ledger.Single(documentId).Attempts.Should().NotContain(a => a.Stage == ProcessingStage.Rerun);
    }

    [Fact]
    public async Task Rerun_posted_twice_with_the_same_key_sends_one_message_and_writes_one_Rerun_attempt()
    {
        var documentId = await DeadLetterAsync();
        var url = $"/api/admin/documents/{documentId:D}/rerun";
        var key = Guid.CreateVersion7();

        using var first = await SendAsync(HttpMethod.Post, url, Operator, idempotencyKey: key);
        using var second = await SendAsync(HttpMethod.Post, url, Operator, idempotencyKey: key);

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await first.Content.ReadFromJsonAsync<RerunResultDto>(Ct)).Should().BeEquivalentTo(
            new { RunId = key, DocumentId = documentId, Queue = "ingest-queue", AlreadyRun = false });
        (await second.Content.ReadFromJsonAsync<RerunResultDto>(Ct)).Should().BeEquivalentTo(
            new { RunId = key, DocumentId = documentId, Queue = "ingest-queue", AlreadyRun = true });
        _queues.Sent[PipelineQueue.Ingest].Should().ContainSingle("one click is one message, however often it is posted");
        _ledger.Single(documentId).Attempts.Should().ContainSingle(a => a.Stage == ProcessingStage.Rerun)
            .Which.Note.Should().Contain("by Ana");
    }

    [Fact]
    public async Task Quarantine_needs_a_reason_and_then_sets_the_document_aside()
    {
        var documentId = await DeadLetterAsync();
        var url = $"/api/admin/documents/{documentId:D}/quarantine";

        using var noReason = await SendAsync(HttpMethod.Post, url, Operator, new QuarantineRequest("  "));
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var done = await SendAsync(HttpMethod.Post, url, Operator, new QuarantineRequest("Corrupt PDF, INC-017."));
        done.StatusCode.Should().Be(HttpStatusCode.OK);
        _ledger.Single(documentId).Status.Should().Be(LedgerStatus.Quarantined);
        _store.Keys.Should().ContainSingle().Which.Should().StartWith("quarantine/");
        _queues.DeadLetterCount(PipelineQueue.Ingest).Should().Be(0);

        using var rerun = await SendAsync(
            HttpMethod.Post, $"/api/admin/documents/{documentId:D}/rerun", Operator, idempotencyKey: Guid.CreateVersion7());
        rerun.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var unknown = await SendAsync(
            HttpMethod.Post, $"/api/admin/documents/{Guid.CreateVersion7():D}/rerun", Operator, idempotencyKey: Guid.CreateVersion7());
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_bad_deploy_flag_breaks_business_routes_and_spares_sign_in_health_and_admin()
    {
        using var before = await SendAsync(HttpMethod.Get, "/api/invoices", Operator);
        before.StatusCode.Should().Be(HttpStatusCode.OK);

        _lab.Flags = new LabFlags { ApiFault = true };
        _tokens.Clear();

        using var invoices = await SendAsync(HttpMethod.Get, "/api/invoices", Operator);
        using var contracts = await SendAsync(HttpMethod.Get, "/api/contracts", Operator);
        using var admin = await SendAsync(HttpMethod.Get, "/api/admin/dead-letters/match", Operator);
        using var health = await SendAsync(HttpMethod.Get, "/health/live", null);

        invoices.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        contracts.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        admin.StatusCode.Should().Be(HttpStatusCode.OK, "the operator must be able to work while the API is broken");
        health.StatusCode.Should().Be(HttpStatusCode.OK);

        _lab.Flags = LabFlags.Off;
        using var after = await SendAsync(HttpMethod.Get, "/api/invoices", Operator);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
