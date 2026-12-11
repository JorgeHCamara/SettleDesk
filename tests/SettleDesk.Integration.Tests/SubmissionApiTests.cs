using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Api.Auth;
using SettleDesk.Application;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Auth;
using SettleDesk.Contracts.Documents;
using SettleDesk.Infrastructure;
using SettleDesk.Testing;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The submissions and documents routes through the real API pipeline and SQL Server.
/// Object storage and the ledger are in-memory here; the AWS adapters are covered by
/// <see cref="LocalStackPipelineTests"/>.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SubmissionApiTests : IDisposable
{
    private const string Broker = "priya@northshore.test";
    private const string Forwarder = "liam@bluewater.test";
    private const string Analyst = "marcus@settledesk.test";

    private readonly InMemoryLedger _ledger = new();
    private readonly InMemoryDocumentStore _store = new();
    private readonly RecordingExtractionPublisher _publisher = new();
    private readonly WebApplicationFactory<JwtOptions> _factory;
    private readonly HttpClient _client;

    public SubmissionApiTests(SqlServerFixture sql)
    {
        _factory = new WebApplicationFactory<JwtOptions>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("Database:ConnectionString", sql.ConnectionString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILedger>().AddSingleton<ILedger>(_ledger);
                services.RemoveAll<IDocumentStore>().AddSingleton<IDocumentStore>(_store);
            });
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<string> TokenAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(email, SqlServerFixture.SeedPassword), TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>(TestContext.Current.CancellationToken))!.AccessToken;
    }

    private static MultipartFormDataContent Form(string? contractReference, params (string Name, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        if (contractReference is not null)
        {
            form.Add(new StringContent(contractReference), "contractReference");
        }

        foreach (var (name, bytes) in files)
        {
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(part, "files", name);
        }

        return form;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static (string, byte[]) Sample(string fileName) => (fileName, Samples.Read(fileName));

    /// <summary>Does what the extract Lambda does for one delivery, with the real extractor and PDF reader.</summary>
    private async Task RunExtractWorkerAsync(string storageKey, int receiveCount)
    {
        var configuration = new ConfigurationBuilder().Build();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddApplication()
            .AddExtractStage(new PipelineOptions())
            .AddDocumentExtraction(configuration)
            .AddSingleton<ILedger>(_ledger)
            .AddSingleton<IDocumentStore>(_store)
            .AddSingleton<IExtractionPublisher>(_publisher)
            .AddSingleton<IIdempotencyStore>(new InMemoryIdempotencyStore())
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ExtractDocumentHandler>().HandleAsync(
            new ExtractDocumentCommand(_store.Bucket, storageKey, "etag", receiveCount), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_three_CTR_1042_documents_go_from_RECEIVED_to_EXTRACTED_with_the_right_fields()
    {
        var token = await TokenAsync(Broker);

        using var upload = await SendAsync(HttpMethod.Post, "/api/submissions", token, Form(
            "CTR-1042", Sample(Samples.BillOfLading), Sample(Samples.CommercialInvoice), Sample(Samples.PackingList)));

        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = (await upload.Content.ReadFromJsonAsync<SubmissionDto>(TestContext.Current.CancellationToken))!;
        upload.Headers.Location!.ToString().Should().Be($"/api/submissions/{created.SubmissionId}");
        created.ContractReference.Should().Be("CTR-1042");
        created.Documents.Should().HaveCount(3).And.OnlyContain(d => d.Status == "RECEIVED" && d.Extraction == null);
        created.Documents.Should().OnlyContain(d => d.Attempts.Count == 1 && d.Attempts[0].Stage == "Upload" && d.Attempts[0].Outcome == "Succeeded");
        _store.Keys.Should().HaveCount(3).And.OnlyContain(key => key.StartsWith($"incoming/{created.SubmissionId:D}/"));

        foreach (var key in _store.Keys)
        {
            await RunExtractWorkerAsync(key, receiveCount: 1);
        }

        using var read = await SendAsync(HttpMethod.Get, $"/api/submissions/{created.SubmissionId}", await TokenAsync(Analyst));
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        var submission = (await read.Content.ReadFromJsonAsync<SubmissionDto>(TestContext.Current.CancellationToken))!;
        submission.Documents.Should().HaveCount(3).And.OnlyContain(d => d.Status == "EXTRACTED");
        submission.Documents.Should().OnlyContain(d =>
            d.Extraction!.ContractReference == "CTR-1042" && d.Extraction.Quantity == 400m && d.Extraction.QuantityUnit == "tonne");

        var invoice = submission.Documents.Single(d => d.FileName == Samples.CommercialInvoice);
        invoice.Extraction!.DocumentType.Should().Be("CommercialInvoice");
        invoice.Extraction.DocumentReference.Should().Be("INV-8841");
        invoice.Extraction.Currency.Should().Be("CAD");
        invoice.Extraction.TotalAmount.Should().Be(288_000.00m);
        invoice.Attempts.Select(a => a.Stage).Should().Equal("Upload", "Extract");
        _publisher.Messages.Select(m => m.DocumentId).Should().BeEquivalentTo(submission.Documents.Select(d => d.DocumentId));
    }

    [Fact]
    public async Task The_corrupt_document_is_NEEDS_ATTENTION_after_three_failed_deliveries()
    {
        using var upload = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(Forwarder), Form(null, Sample(Samples.Corrupt)));
        upload.StatusCode.Should().Be(HttpStatusCode.Created);
        var document = (await upload.Content.ReadFromJsonAsync<SubmissionDto>(TestContext.Current.CancellationToken))!.Documents.Single();

        for (var receiveCount = 1; receiveCount <= 3; receiveCount++)
        {
            var deliver = () => RunExtractWorkerAsync(_store.Keys.Single(), receiveCount);
            await deliver.Should().ThrowAsync<DocumentUnreadableException>();
        }

        using var read = await SendAsync(HttpMethod.Get, $"/api/documents/{document.DocumentId}", await TokenAsync(Analyst));
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        var status = (await read.Content.ReadFromJsonAsync<DocumentStatusDto>(TestContext.Current.CancellationToken))!;
        status.Status.Should().Be("NEEDS_ATTENTION");
        status.Extraction.Should().BeNull();
        status.Attempts.Should().HaveCount(4);
        status.Attempts.Skip(1).Should().OnlyContain(a =>
            a.Stage == "Extract" && a.Outcome == "Failed" && a.Error == "DocumentUnreadableException: The file is not a readable PDF.");
        status.Attempts.Skip(1).Select(a => a.ReceiveCount).Should().Equal(1, 2, 3);
        _publisher.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("marcus@settledesk.test")]
    [InlineData("sofia@harbourandgrain.test")]
    [InlineData("ana@settledesk.test")]
    public async Task Only_brokers_and_forwarders_may_upload(string email)
    {
        using var response = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(email), Form(null, Sample(Samples.CommercialInvoice)));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _store.Keys.Should().BeEmpty();
    }

    [Theory]
    [InlineData("POST", "/api/submissions")]
    [InlineData("GET", "/api/submissions/5b3f1c2e-0000-4000-8000-000000000001")]
    [InlineData("GET", "/api/documents/d0c5e7a1-0000-4000-8000-000000000001")]
    public async Task The_routes_reject_requests_without_a_token(string method, string url)
    {
        using var response = await SendAsync(new HttpMethod(method), url, token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Four_documents_are_rejected_with_validation_problem_details()
    {
        var invoice = Sample(Samples.CommercialInvoice);

        using var response = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(Broker), Form(null, invoice, invoice, invoice, invoice));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("between 1 and 3 documents");
        _store.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_that_is_not_a_pdf_is_rejected()
    {
        using var response = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(Broker), Form(null, ("photo.pdf", "GIF89a not a pdf"u8.ToArray())));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain("photo.pdf is not a PDF file.");
    }

    [Fact]
    public async Task A_request_that_is_not_multipart_is_rejected_with_415()
    {
        using var response = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(Broker), JsonContent.Create(new { files = Array.Empty<string>() }));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _store.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_storage_outage_returns_503_and_the_document_is_NEEDS_ATTENTION()
    {
        _store.FailWrites = true;

        using var response = await SendAsync(
            HttpMethod.Post, "/api/submissions", await TokenAsync(Broker), Form(null, Sample(Samples.PackingList)));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Unknown_ids_return_404_problem_details()
    {
        var token = await TokenAsync(Analyst);

        using var document = await SendAsync(HttpMethod.Get, $"/api/documents/{Guid.NewGuid()}", token);
        using var submission = await SendAsync(HttpMethod.Get, $"/api/submissions/{Guid.NewGuid()}", token);

        document.StatusCode.Should().Be(HttpStatusCode.NotFound);
        submission.StatusCode.Should().Be(HttpStatusCode.NotFound);
        document.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task The_OpenAPI_document_lists_the_new_routes()
    {
        var document = await _client.GetStringAsync("/api/openapi/v1.json", TestContext.Current.CancellationToken);

        document.Should().Contain("/api/submissions").And.Contain("/api/documents/{id}");
    }
}
