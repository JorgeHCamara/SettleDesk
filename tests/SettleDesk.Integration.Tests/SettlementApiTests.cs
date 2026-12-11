using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Api.Auth;
using SettleDesk.Application;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Settlement;
using SettleDesk.Contracts.Auth;
using SettleDesk.Contracts.Documents;
using SettleDesk.Contracts.Messages;
using SettleDesk.Contracts.Settlement;
using SettleDesk.Contracts.Trade;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Persistence.Seed;
using SettleDesk.Testing;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The Phase 3 acceptance flow through the real API, the real matching code and SQL Server:
/// upload, extract, match, realize 392 tonnes, resolve with a note, release. Object storage, the
/// ledger and the idempotency store are in memory here; their AWS adapters are covered by
/// <see cref="LocalStackSettlementTests"/>. Each test gets its own database, because the flow
/// realizes a seeded delivery.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SettlementApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Broker = "priya@northshore.test";
    private const string Shipper = "sofia@harbourandgrain.test";
    private const string Analyst = SeedData.AnalystEmail;
    private const string Operator = "ana@settledesk.test";

    private static readonly Guid Ctr1042Delivery = new("de11fe47-0000-4000-8000-000000000001");

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly InMemoryIdempotencyStore _idempotency = new();
    private readonly RecordingExtractionPublisher _publisher = new();
    private readonly Dictionary<string, string> _tokens = [];
    private string _connectionString = string.Empty;
    private WebApplicationFactory<JwtOptions> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await sql.CreateDatabaseAsync($"SettleDeskDesk_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<JwtOptions>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("Database:ConnectionString", _connectionString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILedger>().AddSingleton<ILedger>(_ledger);
                services.RemoveAll<IDocumentStore>().AddSingleton<IDocumentStore>(_store);
                services.RemoveAll<IIdempotencyStore>().AddSingleton<IIdempotencyStore>(_idempotency);
            });
        });
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private IConfiguration WorkerConfiguration => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "SqlServer",
            ["Database:ConnectionString"] = _connectionString,
        })
        .Build();

    /// <summary>The services of a worker, with the real relational store and the in-memory AWS stand-ins.</summary>
    private ServiceProvider WorkerServices() => new ServiceCollection()
        .AddLogging()
        .AddSingleton(TimeProvider.System)
        .AddApplication()
        .AddExtractStage(new PipelineOptions())
        .AddMatchStage(new PipelineOptions())
        .AddInfrastructure(WorkerConfiguration)
        .AddDocumentExtraction(WorkerConfiguration)
        .AddSingleton<ILedger>(_ledger)
        .AddSingleton<IDocumentStore>(_store)
        .AddSingleton<IIdempotencyStore>(_idempotency)
        .AddSingleton<IExtractionPublisher>(_publisher)
        .BuildServiceProvider();

    private async Task<string> TokenAsync(string email)
    {
        if (!_tokens.TryGetValue(email, out var token))
        {
            var response = await _client.PostAsJsonAsync(
                "/api/auth/login", new LoginRequest(email, SqlServerFixture.SeedPassword), TestContext.Current.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            token = (await response.Content.ReadFromJsonAsync<LoginResponse>(TestContext.Current.CancellationToken))!.AccessToken;
            _tokens[email] = token;
        }

        return token;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? email, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is HttpContent content)
        {
            request.Content = content;
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (email is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(email));
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<T> GetAsync<T>(string url, string email)
    {
        using var response = await SendAsync(HttpMethod.Get, url, email);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Priya uploads the three CTR-1042 documents and the extract worker reads them.</summary>
    private async Task<(SubmissionDto Submission, IReadOnlyList<DocumentExtractedMessage> Messages)> UploadAndExtractAsync()
    {
        using var form = new MultipartFormDataContent { { new StringContent("CTR-1042"), "contractReference" } };
        foreach (var name in new[] { Samples.BillOfLading, Samples.CommercialInvoice, Samples.PackingList })
        {
            var part = new ByteArrayContent(Samples.Read(name));
            part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(part, "files", name);
        }

        using var upload = await SendAsync(HttpMethod.Post, "/api/submissions", Broker, form);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var submission = (await upload.Content.ReadFromJsonAsync<SubmissionDto>(TestContext.Current.CancellationToken))!;

        await using var services = WorkerServices();
        foreach (var key in _store.Keys)
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ExtractDocumentHandler>().HandleAsync(
                new ExtractDocumentCommand(_store.Bucket, key, null, 1), TestContext.Current.CancellationToken);
        }

        return (submission, _publisher.Messages);
    }

    private async Task MatchAsync(DocumentExtractedMessage message, int receiveCount = 1)
    {
        await using var services = WorkerServices();
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MatchDocumentHandler>().HandleAsync(
            new MatchDocumentCommand(message, receiveCount), TestContext.Current.CancellationToken);
    }

    private async Task<string> StatusOfAsync(Guid documentId) =>
        (await GetAsync<DocumentStatusDto>($"/api/documents/{documentId}", Analyst)).Status;

    [Fact]
    public async Task Upload_to_settlement_matched_then_held_at_392_tonnes_then_resolved_with_a_note_and_released()
    {
        using var rejections = new RejectionCounter();
        var (submission, messages) = await UploadAndExtractAsync();
        messages.Should().HaveCount(3);

        // ---- Happy path: the invoice is Matched and every document is COMPLETED. ----
        foreach (var message in messages)
        {
            await MatchAsync(message);
        }

        var invoice = (await GetAsync<List<InvoiceDto>>("/api/invoices", Broker)).Should().ContainSingle().Subject;
        invoice.Should().BeEquivalentTo(new
        {
            Reference = "INV-8841",
            IssuerName = "Wascana Plains Grain Co-operative",
            ContractId = SeedData.Ctr1042Id,
            ContractReference = "CTR-1042",
            DeliveryId = Ctr1042Delivery,
            Amount = 288_000.00m,
            Currency = "CAD",
            Quantity = 400m,
            QuantityUnit = "tonne",
            Status = "Matched",
        });
        invoice.Discrepancies.Should().BeEmpty();
        foreach (var document in submission.Documents)
        {
            (await StatusOfAsync(document.DocumentId)).Should().Be("COMPLETED");
        }

        var queue = await GetAsync<SettlementQueueDto>("/api/settlement/queue", Analyst);
        queue.Held.Should().BeEmpty();
        queue.Proposed.Should().ContainSingle().Which.Id.Should().Be(invoice.Id);

        // ---- The same SQS message again: still one invoice, one more rejection counted. ----
        await MatchAsync(messages.Single(m => m.DocumentId == invoice.DocumentId), receiveCount: 2);

        (await GetAsync<List<InvoiceDto>>("/api/invoices", Analyst)).Should().ContainSingle();
        rejections.Count(ProcessingStage.Match).Should().Be(1);

        // ---- Sofia confirms 392 of 400 tonnes: QuantityMismatch, invoice Held. ----
        using (var realized = await SendAsync(
            HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(392m, new DateOnly(2026, 11, 18))))
        {
            realized.StatusCode.Should().Be(HttpStatusCode.OK);
            (await realized.Content.ReadFromJsonAsync<DeliveryDto>(TestContext.Current.CancellationToken)).Should().BeEquivalentTo(new
            {
                Id = Ctr1042Delivery,
                PlannedQuantity = 400m,
                RealizedQuantity = 392m,
                Status = "Realized",
                RealizedOn = new DateOnly(2026, 11, 18),
            });
        }

        queue = await GetAsync<SettlementQueueDto>("/api/settlement/queue", Analyst);
        queue.Proposed.Should().BeEmpty();
        var held = queue.Held.Should().ContainSingle().Subject;
        held.Status.Should().Be("Held");
        var discrepancy = held.Discrepancies.Should().ContainSingle().Subject;
        discrepancy.Should().BeEquivalentTo(new
        {
            Type = "QuantityMismatch",
            Expected = "392 tonne",
            Actual = "400 tonne",
            Detail = "Invoice INV-8841 bills 400 tonne; the realized delivery for CTR-1042 is 392.",
            Status = "Open",
            ResolutionNote = (string?)null,
        });
        (await StatusOfAsync(invoice.DocumentId)).Should().Be("NEEDS_ATTENTION");

        // ---- Marcus cannot release yet, must give a note, then resolves and releases. ----
        using (var early = await SendAsync(HttpMethod.Post, $"/api/invoices/{invoice.Id}/release", Analyst))
        {
            early.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await early.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("Resolve every discrepancy");
        }

        using (var noNote = await SendAsync(
            HttpMethod.Post, $"/api/discrepancies/{discrepancy.Id}/resolve", Analyst, new ResolveDiscrepancyRequest("  ")))
        {
            noNote.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await noNote.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("note");
        }

        const string Note = "Short-shipped 8 tonnes; credit note CN-221 agreed with Wascana Plains.";
        using (var resolved = await SendAsync(
            HttpMethod.Post, $"/api/discrepancies/{discrepancy.Id}/resolve", Analyst, new ResolveDiscrepancyRequest(Note)))
        {
            resolved.StatusCode.Should().Be(HttpStatusCode.OK);
            var after = (await resolved.Content.ReadFromJsonAsync<InvoiceDto>(TestContext.Current.CancellationToken))!;
            after.Status.Should().Be("Held", "resolving does not release");
            after.Discrepancies.Should().ContainSingle().Which.Should().BeEquivalentTo(
                new { Status = "Resolved", ResolutionNote = Note, ResolvedBy = Analyst });
        }

        using (var released = await SendAsync(HttpMethod.Post, $"/api/invoices/{invoice.Id}/release", Analyst))
        {
            released.StatusCode.Should().Be(HttpStatusCode.OK);
            (await released.Content.ReadFromJsonAsync<InvoiceDto>(TestContext.Current.CancellationToken)).Should().BeEquivalentTo(
                new { Status = "Released", ReleasedBy = Analyst });
        }

        (await StatusOfAsync(invoice.DocumentId)).Should().Be("COMPLETED");
        queue = await GetAsync<SettlementQueueDto>("/api/settlement/queue", Analyst);
        queue.Held.Should().BeEmpty();
        queue.Proposed.Should().BeEmpty();

        // ---- What is left behind: one settlement line and the whole audit trail. ----
        await using var db = SqlServerFixture.CreateContext(_connectionString);
        (await db.SettlementLines.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken))
            .Should().ContainSingle().Which.Should().BeEquivalentTo(
                new { InvoiceId = invoice.Id, Quantity = 400m, Amount = 288_000.00m, Currency = "CAD", DeliveryId = Ctr1042Delivery });

        var audit = await GetAsync<List<AuditEntryDto>>("/api/audit", Operator);
        audit.Select(a => (a.Action, a.Actor)).Should().BeEquivalentTo(
        [
            (AuditActions.InvoiceMatched, AuditEntry.MatchWorker),
            (AuditActions.DeliveryRealized, Shipper),
            (AuditActions.InvoiceHeld, Shipper),
            (AuditActions.DiscrepancyResolved, Analyst),
            (AuditActions.InvoiceReleased, Analyst),
        ]);
        audit[0].Action.Should().Be(AuditActions.InvoiceReleased, "the newest entry comes first");
        audit[^1].Action.Should().Be(AuditActions.InvoiceMatched);
        (await GetAsync<List<AuditEntryDto>>($"/api/audit?entityId={invoice.Id}", Analyst)).Select(a => a.Action).Should().BeEquivalentTo(
            [AuditActions.InvoiceMatched, AuditActions.InvoiceHeld, AuditActions.InvoiceReleased]);

        // ---- Nothing can be done twice. ----
        using var secondRelease = await SendAsync(HttpMethod.Post, $"/api/invoices/{invoice.Id}/release", Analyst);
        using var secondResolve = await SendAsync(
            HttpMethod.Post, $"/api/discrepancies/{discrepancy.Id}/resolve", Analyst, new ResolveDiscrepancyRequest("Again."));
        using var secondRealize = await SendAsync(
            HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(400m, null));
        secondRelease.StatusCode.Should().Be(HttpStatusCode.Conflict);
        secondResolve.StatusCode.Should().Be(HttpStatusCode.Conflict);
        secondRealize.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>
    /// The headline scenario of the canola example (issue #10): all 400 tonnes arrive, but with
    /// 2.5 percent dockage against the contract's allowance of 1.0 percent.
    /// </summary>
    [Fact]
    public async Task Dockage_of_2_5_percent_holds_the_invoice_with_a_quality_adjustment_that_the_analyst_resolves_and_releases()
    {
        (await GetAsync<List<ContractDto>>("/api/contracts", Broker)).Single(c => c.Reference == "CTR-1042").Should().BeEquivalentTo(
            new { Commodity = "Canola, No. 1 Canada", Unit = "tonne", UnitPrice = 720.00m, Currency = "CAD", TotalValue = 288_000.00m, Grade = "No. 1 Canada", DockageAllowancePercent = 1.0m });

        var (_, messages) = await UploadAndExtractAsync();
        foreach (var message in messages)
        {
            await MatchAsync(message);
        }

        var invoice = (await GetAsync<List<InvoiceDto>>("/api/invoices", Broker)).Should().ContainSingle().Subject;
        invoice.Status.Should().Be("Matched", "the seeded canola contract settles on the happy path until the unload says otherwise");

        // ---- Sofia confirms all 400 tonnes, No. 1 Canada, with 2.5 percent dockage. ----
        using (var realized = await SendAsync(
            HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper,
            new RealizeDeliveryRequest(400m, new DateOnly(2026, 11, 18), "No. 1 Canada", 2.5m)))
        {
            realized.StatusCode.Should().Be(HttpStatusCode.OK);
            (await realized.Content.ReadFromJsonAsync<DeliveryDto>(TestContext.Current.CancellationToken)).Should().BeEquivalentTo(new
            {
                RealizedQuantity = 400m,
                Status = "Realized",
                ContractGrade = "No. 1 Canada",
                DockageAllowancePercent = 1.0m,
                RealizedGrade = "No. 1 Canada",
                RealizedDockagePercent = 2.5m,
            });
        }

        var held = (await GetAsync<SettlementQueueDto>("/api/settlement/queue", Analyst)).Held.Should().ContainSingle().Subject;
        held.Status.Should().Be("Held");
        var discrepancy = held.Discrepancies.Should().ContainSingle().Subject;
        discrepancy.Should().BeEquivalentTo(new
        {
            Type = "QualityAdjustment",
            Expected = "dockage up to 1 %",
            Actual = "dockage 2.5 %",
            Detail = "The delivery for CTR-1042 unloaded with 2.5 % dockage; the contract allows 1 %. "
                + "The 1.5 points above the allowance change the price by CAD -10.80 per tonne, "
                + "CAD -4,320.00 on the 400 tonne of invoice INV-8841.",
            PriceAdjustmentPerUnit = -10.80m,
            Status = "Open",
        });
        (await StatusOfAsync(invoice.DocumentId)).Should().Be("NEEDS_ATTENTION");

        // ---- Marcus cannot release a held invoice; he resolves with a note, then releases. ----
        using (var early = await SendAsync(HttpMethod.Post, $"/api/invoices/{invoice.Id}/release", Analyst))
        {
            early.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        const string Note = "Dockage 2.5 % confirmed by the terminal; credit note CN-305 for CAD 4,320.00 agreed with Wascana Plains.";
        using (var resolved = await SendAsync(
            HttpMethod.Post, $"/api/discrepancies/{discrepancy.Id}/resolve", Analyst, new ResolveDiscrepancyRequest(Note)))
        {
            resolved.StatusCode.Should().Be(HttpStatusCode.OK);
            (await resolved.Content.ReadFromJsonAsync<InvoiceDto>(TestContext.Current.CancellationToken))!.Discrepancies.Should().ContainSingle()
                .Which.Should().BeEquivalentTo(new { Status = "Resolved", ResolutionNote = Note, ResolvedBy = Analyst, PriceAdjustmentPerUnit = -10.80m });
        }

        using (var released = await SendAsync(HttpMethod.Post, $"/api/invoices/{invoice.Id}/release", Analyst))
        {
            released.StatusCode.Should().Be(HttpStatusCode.OK);
            (await released.Content.ReadFromJsonAsync<InvoiceDto>(TestContext.Current.CancellationToken)).Should().BeEquivalentTo(
                new { Status = "Released", ReleasedBy = Analyst });
        }

        (await StatusOfAsync(invoice.DocumentId)).Should().Be("COMPLETED");
        var audit = await GetAsync<List<AuditEntryDto>>("/api/audit", Operator);
        audit.Single(a => a.Action == AuditActions.DeliveryRealized).Detail.Should().Be(
            "Realized 400 of 400 planned. Unload: grade No. 1 Canada, dockage 2.5 %.");
        audit.Single(a => a.Action == AuditActions.DiscrepancyResolved).Detail.Should().StartWith("QualityAdjustment on INV-8841 resolved:");
    }

    [Fact]
    public async Task The_shipper_cannot_report_dockage_outside_0_to_100_percent()
    {
        using var response = await SendAsync(
            HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(400m, null, "No. 1 Canada", 140m));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("Dockage is a percentage");
    }

    [Fact]
    public async Task An_invoice_that_arrives_after_392_tonnes_were_realized_is_held_at_once()
    {
        using (var realized = await SendAsync(
            HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(392m, null)))
        {
            realized.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var (_, messages) = await UploadAndExtractAsync();
        foreach (var message in messages)
        {
            await MatchAsync(message);
        }

        var queue = await GetAsync<SettlementQueueDto>("/api/settlement/queue", Analyst);
        var held = queue.Held.Should().ContainSingle().Subject;
        held.Discrepancies.Should().ContainSingle().Which.Type.Should().Be("QuantityMismatch");
        (await StatusOfAsync(held.DocumentId)).Should().Be("NEEDS_ATTENTION");
    }

    [Fact]
    public async Task Two_workers_racing_on_the_same_invoice_commit_exactly_one_with_its_discrepancy_and_audit_entry()
    {
        var now = DateTimeOffset.UtcNow;
        var documentId = await ADocumentIdAsync();

        async Task<bool> AddAsync()
        {
            await using var services = WorkerServices();
            await using var scope = services.CreateAsyncScope();
            var invoice = new Invoice(
                Guid.CreateVersion7(), "INV-RACE-1", "Unknown Trading SA", null, null, null, documentId, Guid.CreateVersion7(),
                1_000m, "CAD", 10m, "tonne", now);
            invoice.ApplyFindings(
                [new MatchFinding(DiscrepancyType.MissingContract, "a known contract", "CTR-9999", "No contract was found for invoice INV-RACE-1.")], now);
            var audit = AuditEntry.For(now, AuditEntry.MatchWorker, AuditActions.InvoiceHeld, AuditActions.InvoiceEntity, invoice.Id, "held");
            return await scope.ServiceProvider.GetRequiredService<ISettlementRepository>()
                .TryAddInvoiceAsync(invoice, [audit], TestContext.Current.CancellationToken);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(AddAsync)));

        results.Count(added => added).Should().Be(1, "the unique index on reference and issuer lets one insert through");
        await using var db = SqlServerFixture.CreateContext(_connectionString);
        var stored = await db.Invoices.AsNoTracking().Include(i => i.Discrepancies)
            .SingleAsync(i => i.Reference == "INV-RACE-1", TestContext.Current.CancellationToken);
        stored.Status.Should().Be(InvoiceStatus.Held);
        stored.Discrepancies.Should().ContainSingle();
        (await db.Discrepancies.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1, "the losers' discrepancies were rolled back with their invoices");
        (await db.AuditEntries.CountAsync(TestContext.Current.CancellationToken)).Should().Be(1, "and so were their audit entries");
    }

    [Fact]
    public async Task The_same_reference_from_another_issuer_is_a_different_invoice()
    {
        var now = DateTimeOffset.UtcNow;
        var documentId = await ADocumentIdAsync();
        await using var services = WorkerServices();

        async Task<bool> AddAsync(Guid? issuerId, string issuerName)
        {
            await using var scope = services.CreateAsyncScope();
            var invoice = new Invoice(
                Guid.CreateVersion7(), "INV-0001", issuerName, issuerId, null, null, documentId, Guid.CreateVersion7(), 1m, "CAD", 1m, "tonne", now);
            return await scope.ServiceProvider.GetRequiredService<ISettlementRepository>()
                .TryAddInvoiceAsync(invoice, [], TestContext.Current.CancellationToken);
        }

        (await AddAsync(SeedData.WascanaPlainsId, "Wascana Plains Grain Co-operative")).Should().BeTrue();
        (await AddAsync(SeedData.PrairieMillsId, "Prairie Mills Inc")).Should().BeTrue("invoice numbers are unique per counterparty only");
        (await AddAsync(SeedData.WascanaPlainsId, "WASCANA PLAINS")).Should().BeFalse();
    }

    [Fact]
    public async Task Desk_routes_are_limited_to_their_roles_and_validate_their_input()
    {
        var unknown = Guid.NewGuid();

        async Task ExpectAsync(HttpStatusCode expected, HttpMethod method, string url, string? email, object? body = null)
        {
            using var response = await SendAsync(method, url, email, body);
            response.StatusCode.Should().Be(expected, $"{method} {url} as {email ?? "nobody"}");
        }

        await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/invoices", null);
        await ExpectAsync(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/settlement/queue", null);
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/settlement/queue", Broker);
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/audit", Shipper);
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Analyst, new RealizeDeliveryRequest(392m, null));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/discrepancies/{unknown}/resolve", Shipper, new ResolveDiscrepancyRequest("Note."));
        await ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/invoices/{unknown}/release", Operator);

        await ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Put, $"/api/deliveries/{unknown}/realize", Shipper, new RealizeDeliveryRequest(392m, null));
        await ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"/api/discrepancies/{unknown}/resolve", Analyst, new ResolveDiscrepancyRequest("Note."));
        await ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"/api/invoices/{unknown}/release", Analyst);

        await ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(-1m, null));
        await ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Put, $"/api/deliveries/{Ctr1042Delivery}/realize", Shipper, new RealizeDeliveryRequest(392m, new DateOnly(2999, 1, 1)));
        await ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Post, $"/api/discrepancies/{unknown}/resolve", Analyst, new ResolveDiscrepancyRequest(new string('x', 1001)));

        (await GetAsync<List<DeliveryDto>>("/api/deliveries", Shipper)).Single(d => d.Id == Ctr1042Delivery).Status.Should().Be("Pending");
    }

    /// <summary>Invoices point at a document row, so the direct repository tests borrow one from an upload.</summary>
    private async Task<Guid> ADocumentIdAsync()
    {
        using var form = new MultipartFormDataContent { { new StringContent("CTR-1042"), "contractReference" } };
        var part = new ByteArrayContent(Samples.Read(Samples.CommercialInvoice));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(part, "files", Samples.CommercialInvoice);
        using var upload = await SendAsync(HttpMethod.Post, "/api/submissions", Broker, form);
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await upload.Content.ReadFromJsonAsync<SubmissionDto>(TestContext.Current.CancellationToken))!.Documents[0].DocumentId;
    }
}
