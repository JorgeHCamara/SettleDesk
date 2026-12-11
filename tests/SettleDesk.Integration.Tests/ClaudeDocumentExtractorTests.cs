using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SettleDesk.Application;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Processing;
using SettleDesk.Contracts.Documents;
using SettleDesk.Contracts.Messages;
using SettleDesk.Domain.Documents;
using SettleDesk.Domain.Processing;
using SettleDesk.Infrastructure;
using SettleDesk.Testing;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The Claude extractor against a stubbed HTTP handler. No request leaves the process: the
/// handler answers what the Messages API would. The real Anthropic SDK builds the requests
/// and reads the responses, and the real PDF reader reads the sample documents.
/// </summary>
public sealed class ClaudeDocumentExtractorTests
{
    private const string TestKey = "test-key-not-a-real-one";

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static IConfiguration Configuration(string provider, string? model = null, string? apiKey = TestKey) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Extraction:Provider"] = provider,
                ["ANTHROPIC_API_KEY"] = apiKey,
                ["ANTHROPIC_MODEL"] = model,
            })
            .Build();

    private static ServiceProvider Services(string provider, StubHandler? handler = null, string? model = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddApplication()
            .AddExtractStage(new PipelineOptions())
            .AddDocumentExtraction(Configuration(provider, model))
            .AddSingleton<ILedger, InMemoryLedger>()
            .AddSingleton<IDocumentStore, InMemoryDocumentStore>()
            .AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>()
            .AddSingleton<IExtractionPublisher, RecordingExtractionPublisher>();
        if (handler is not null)
        {
            // The only thing the tests replace: where the SDK sends its HTTP requests.
#pragma warning disable CA2000 // The client lives as long as the service provider of the test.
            services.RemoveAll<AnthropicClient>().AddSingleton(new AnthropicClient
            {
                ApiKey = TestKey,
                HttpClient = new HttpClient(handler),
                MaxRetries = 2,
            });
#pragma warning restore CA2000
        }

        return services.BuildServiceProvider();
    }

    private static DocumentContent Sample(string fileName) => new("test-documents", "incoming/x/y.pdf", "etag", Samples.Read(fileName));

    private static async Task<ExtractedDocument> DeterministicAsync(string fileName)
    {
        await using var services = Services("Deterministic");
        return await services.GetRequiredService<IDocumentExtractor>().ExtractAsync(Sample(fileName), TestContext.Current.CancellationToken);
    }

    private static string Json(ExtractedDocument document) => JsonSerializer.Serialize(document, Web);

    [Theory]
    [InlineData(Samples.CommercialInvoice)]
    [InlineData(Samples.BillOfLading)]
    [InlineData(Samples.PackingList)]
    public async Task Claude_returns_the_same_fields_as_the_deterministic_extractor(string fileName)
    {
        var expected = await DeterministicAsync(fileName);
        using var handler = new StubHandler(StubHandler.Answer(Json(expected)));
        await using var services = Services("Claude", handler);

        var extracted = await services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(fileName), TestContext.Current.CancellationToken);

        extracted.Should().BeEquivalentTo(expected);
        handler.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task The_request_carries_the_model_the_prompts_the_document_text_and_the_schema()
    {
        var expected = await DeterministicAsync(Samples.CommercialInvoice);
        using var handler = new StubHandler(StubHandler.Answer(Json(expected)));
        await using var services = Services("Claude", handler, model: "claude-haiku-test-model");

        await services.GetRequiredService<IDocumentExtractor>().ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        var request = handler.Requests.Should().ContainSingle().Subject;
        request.Path.Should().Be("/v1/messages");
        request.Credential.Should().Be(TestKey, "the key from ANTHROPIC_API_KEY authenticates the request");
        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        root.GetProperty("model").GetString().Should().Be("claude-haiku-test-model", "the model id comes from ANTHROPIC_MODEL");
        root.GetProperty("max_tokens").GetInt32().Should().BeGreaterThan(0);
        root.GetProperty("system").ToString().Should().Contain("You read one trade document").And.Contain("Never guess");

        var messages = root.GetProperty("messages");
        messages.GetArrayLength().Should().Be(1);
        messages[0].GetProperty("role").GetString().Should().Be("user");
        messages[0].GetProperty("content").ToString().Should()
            .Contain("<document>").And.Contain("INV-8841").And.Contain("CTR-1042").And.Contain("288,000.00")
            .And.NotContain("{{document_text}}");

        var config = root.GetProperty("output_config");
        config.GetProperty("effort").GetString().Should().Be("low");
        var format = config.GetProperty("format");
        format.GetProperty("type").GetString().Should().Be("json_schema");
        var schema = format.GetProperty("schema");
        schema.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();

        // The schema and the contract cannot drift apart: same property names, all required.
        using var contract = JsonDocument.Parse(Json(expected));
        var contractNames = contract.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(contractNames);
        schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Should().BeEquivalentTo(contractNames);
        schema.GetProperty("properties").GetProperty("parties").GetProperty("properties").EnumerateObject().Select(p => p.Name)
            .Should().BeEquivalentTo(contract.RootElement.GetProperty("parties").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task The_default_model_is_Haiku()
    {
        var expected = await DeterministicAsync(Samples.PackingList);
        using var handler = new StubHandler(StubHandler.Answer(Json(expected)));
        await using var services = Services("Claude", handler);

        await services.GetRequiredService<IDocumentExtractor>().ExtractAsync(Sample(Samples.PackingList), TestContext.Current.CancellationToken);

        using var body = JsonDocument.Parse(handler.Requests.Single().Body);
        body.RootElement.GetProperty("model").GetString().Should().Be("claude-haiku-5-5");
    }

    [Fact]
    public async Task What_a_model_may_vary_is_tidied_before_validation()
    {
        var expected = await DeterministicAsync(Samples.CommercialInvoice);
        var untidy = expected with
        {
            DocumentReference = "  INV-8841 ",
            Currency = "cad",
            QuantityUnit = " Tonne",
            PortOfLoading = "   ",
        };
        using var handler = new StubHandler(StubHandler.Answer(Json(untidy)));
        await using var services = Services("Claude", handler);

        var extracted = await services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        extracted.Should().BeEquivalentTo(expected with { PortOfLoading = null });
    }

    [Fact]
    public async Task An_answer_that_fails_validation_is_sent_back_with_the_errors_and_the_next_one_is_used()
    {
        var expected = await DeterministicAsync(Samples.CommercialInvoice);
        using var handler = new StubHandler(
            StubHandler.Answer(Json(expected with { TotalAmount = null, Currency = "Canadian dollars" })),
            StubHandler.Answer(Json(expected)));
        await using var services = Services("Claude", handler);

        var extracted = await services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        extracted.TotalAmount.Should().Be(288_000.00m);
        handler.Requests.Should().HaveCount(2);
        using var retry = JsonDocument.Parse(handler.Requests[1].Body);
        var messages = retry.RootElement.GetProperty("messages");
        messages.EnumerateArray().Select(m => m.GetProperty("role").GetString()).Should().Equal("user", "assistant", "user");
        messages[1].GetProperty("content").ToString().Should().Contain("Canadian dollars", "the model sees its own answer");
        messages[2].GetProperty("content").ToString().Should()
            .Contain("did not pass validation").And.Contain("Total Amount").And.Contain("Currency");
    }

    [Fact]
    public async Task Three_invalid_answers_make_the_document_unreadable()
    {
        using var handler = new StubHandler(StubHandler.Answer("""{"documentType":"Receipt","documentReference":"R-1"}"""));
        await using var services = Services("Claude", handler);

        var extract = () => services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<DocumentUnreadableException>()).WithMessage("*not valid after 3 attempts*");
        handler.Requests.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("refusal", "*declined*")]
    [InlineData("max_tokens", "*cut off*")]
    public async Task A_refusal_or_a_truncated_answer_is_not_read_as_fields(string stopReason, string message)
    {
        var expected = await DeterministicAsync(Samples.CommercialInvoice);
        using var handler = new StubHandler(StubHandler.Answer(Json(expected), stopReason));
        await using var services = Services("Claude", handler);

        var extract = () => services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        (await extract.Should().ThrowAsync<DocumentUnreadableException>()).WithMessage(message);
        handler.Requests.Should().ContainSingle("neither is worth asking again with the same input");
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_error")]
    [InlineData((HttpStatusCode)529, "overloaded_error")]
    [InlineData(HttpStatusCode.InternalServerError, "api_error")]
    public async Task Transient_API_errors_are_retried(HttpStatusCode status, string errorType)
    {
        var expected = await DeterministicAsync(Samples.BillOfLading);
        using var handler = new StubHandler(StubHandler.Error(status, errorType), StubHandler.Answer(Json(expected)));
        await using var services = Services("Claude", handler);

        var extracted = await services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.BillOfLading), TestContext.Current.CancellationToken);

        extracted.DocumentReference.Should().Be(expected.DocumentReference);
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_rejected_key_is_a_configuration_error_that_names_the_variable_and_not_the_key()
    {
        using var handler = new StubHandler(StubHandler.Error(HttpStatusCode.Unauthorized, "authentication_error"));
        await using var services = Services("Claude", handler);

        var extract = () => services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.CommercialInvoice), TestContext.Current.CancellationToken);

        var thrown = await extract.Should().ThrowAsync<InvalidOperationException>();
        thrown.WithMessage("*ANTHROPIC_API_KEY*");
        thrown.Which.Message.Should().NotContain(TestKey);
        handler.Requests.Should().ContainSingle("a wrong key is not retried");
    }

    [Fact]
    public async Task Without_a_key_the_host_starts_and_the_first_extraction_says_what_is_missing()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddDocumentExtraction(Configuration("Claude", apiKey: " "))
            .BuildServiceProvider();

        var resolve = () => services.GetRequiredService<IDocumentExtractor>();

        resolve.Should().Throw<InvalidOperationException>().WithMessage("*ANTHROPIC_API_KEY is not set*");
    }

    [Fact]
    public async Task A_corrupt_PDF_fails_before_anything_is_sent()
    {
        using var handler = new StubHandler(StubHandler.Answer("{}"));
        await using var services = Services("Claude", handler);

        var extract = () => services.GetRequiredService<IDocumentExtractor>()
            .ExtractAsync(Sample(Samples.Corrupt), TestContext.Current.CancellationToken);

        await extract.Should().ThrowAsync<DocumentUnreadableException>();
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Swapping_the_provider_changes_nothing_else_in_the_extract_stage()
    {
        var expected = await DeterministicAsync(Samples.CommercialInvoice);
        using var handler = new StubHandler(StubHandler.Answer(Json(expected)));

        var deterministic = await RunStageAsync(Services("Deterministic"));
        var claude = await RunStageAsync(Services("Claude", handler));

        claude.Ledger.Status.Should().Be(LedgerStatus.Extracted);
        claude.Ledger.ExtractionResultJson.Should().Be(deterministic.Ledger.ExtractionResultJson, "the stored result is the same contract");
        claude.Ledger.IdempotencyKey.Should().Be(deterministic.Ledger.IdempotencyKey);
        claude.Ledger.Attempts.Should().ContainSingle().Which.Outcome.Should().Be(AttemptOutcome.Succeeded);
        claude.Published.Should().BeEquivalentTo(deterministic.Published, options => options.Excluding(m => m.ExtractedAt));
        handler.Requests.Should().ContainSingle();
    }

    private static async Task<(LedgerItem Ledger, DocumentExtractedMessage Published)> RunStageAsync(ServiceProvider provider)
    {
        await using var services = provider;
        var submissionId = Guid.Parse("5b000000-0000-4000-8000-000000000009");
        var documentId = Guid.Parse("d0c00000-0000-4000-8000-000000000009");
        var key = Document.BuildStorageKey(submissionId, documentId);
        ((InMemoryDocumentStore)services.GetRequiredService<IDocumentStore>()).Put(key, Samples.Read(Samples.CommercialInvoice));

        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ExtractDocumentHandler>().HandleAsync(
            new ExtractDocumentCommand("test-documents", key, "etag-1", 1), TestContext.Current.CancellationToken);

        var ledger = (InMemoryLedger)services.GetRequiredService<ILedger>();
        var publisher = (RecordingExtractionPublisher)services.GetRequiredService<IExtractionPublisher>();
        return (ledger.Single(documentId), publisher.Messages.Single());
    }

    /// <summary>Credential is whatever the SDK sent to authenticate: x-api-key or the Authorization header.</summary>
    internal sealed record RecordedRequest(string Path, string? Credential, string Body);

    /// <summary>Answers in order; the last answer repeats. Records what was asked.</summary>
    internal sealed class StubHandler(params Func<HttpResponseMessage>[] answers) : HttpMessageHandler
    {
        private readonly List<RecordedRequest> _requests = [];

        public IReadOnlyList<RecordedRequest> Requests => _requests;

        public static Func<HttpResponseMessage> Answer(string text, string stopReason = "end_turn") => () =>
        {
            var message = new
            {
                id = "msg_test_0001",
                type = "message",
                role = "assistant",
                model = "claude-haiku-5-5",
                content = new object[] { new { type = "text", text } },
                stop_reason = stopReason,
                stop_sequence = (string?)null,
                usage = new { input_tokens = 900, output_tokens = 180, cache_creation_input_tokens = 0, cache_read_input_tokens = 0 },
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json"),
            };
        };

        public static Func<HttpResponseMessage> Error(HttpStatusCode status, string type) => () =>
        {
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { type = "error", error = new { type, message = "Stubbed error." }, request_id = "req_test_0001" }),
                    Encoding.UTF8,
                    "application/json"),
            };

            // Keeps the SDK's retry wait out of the test run.
            response.Headers.TryAddWithoutValidation("retry-after-ms", "1");
            return response;
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            _requests.Add(new RecordedRequest(
                request.RequestUri!.AbsolutePath,
                request.Headers.TryGetValues("x-api-key", out var keys) ? keys.Single() : request.Headers.Authorization?.Parameter,
                body));
            return answers[Math.Min(_requests.Count, answers.Length) - 1]();
        }
    }
}
