using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using SettleDesk.Api.Auth;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Contracts.Auth;
using SettleDesk.Contracts.Reconciliation;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Infrastructure.Configuration;
using SettleDesk.Testing;
using SettleDesk.Workers.Reconcile;

namespace SettleDesk.Integration.Tests;

/// <summary>
/// The reconcile function with its real composition root and SQL Server, then the reports
/// through the real API. The ledger scan and the state machine trigger are in memory; the
/// state machine itself is run against LocalStack by hand (docs/PROGRESS.md, Phase 6).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ReconciliationTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Operator = "ana@settledesk.test";
    private const string Analyst = "marcus@settledesk.test";
    private const string Broker = "priya@northshore.test";

    private readonly FakeLedgerScan _ledger = new();
    private readonly FakeTrigger _trigger = new();
    private readonly Dictionary<string, string> _tokens = [];
    private string _connectionString = string.Empty;
    private WebApplicationFactory<JwtOptions> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await sql.CreateDatabaseAsync($"SettleDeskReconcile_{Guid.NewGuid():N}");
        _factory = new WebApplicationFactory<JwtOptions>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("Database:ConnectionString", _connectionString);
            builder.ConfigureTestServices(services =>
                services.RemoveAll<IReconciliationTrigger>().AddSingleton<IReconciliationTrigger>(_trigger));
        });
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Function CreateFunction(RecordingMetrics? metrics = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqlServer",
                ["Database:ConnectionString"] = _connectionString,
            })
            .Build();
        var services = new ServiceCollection();
        Startup.AddReconcileWorker(services, configuration);
        services.RemoveAll<ILedgerScan>().AddSingleton<ILedgerScan>(_ledger);
        if (metrics is not null)
        {
            services.RemoveAll<IMetrics>().AddSingleton<IMetrics>(metrics);
        }

        return new Function(services.BuildServiceProvider());
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? email, Guid? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (idempotencyKey is { } key)
        {
            request.Headers.Add("Idempotency-Key", key.ToString("D"));
        }

        if (method == HttpMethod.Post)
        {
            request.Content = JsonContent.Create(new { });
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

    [Fact]
    public async Task The_state_machines_steps_produce_one_completed_report_that_the_API_shows()
    {
        var stuck = Guid.NewGuid();
        _ledger.Items.Add(Item(stuck, LedgerStatus.NeedsAttention));
        _ledger.Items.Add(Item(Guid.NewGuid(), LedgerStatus.Completed));
        var metrics = new RecordingMetrics();
        var function = CreateFunction(metrics);
        var context = new FakeLambdaContext("settledesk-reconcile");
        var runId = $"test-{Guid.NewGuid():D}";

        var reconciled = await function.HandleAsync(new ReconcileRequest { Action = "reconcile", RunId = runId }, context);
        var retried = await function.HandleAsync(new ReconcileRequest { Action = "reconcile", RunId = runId }, context);
        var reported = await function.HandleAsync(new ReconcileRequest { Action = "report", RunId = runId }, context);

        reconciled.Status.Should().Be("Running");
        retried.Should().Be(reconciled, "a retried step finds its own report");
        reported.Status.Should().Be("Completed");
        metrics.Flushes.Should().Be(3);

        using var list = await SendAsync(HttpMethod.Get, "/api/reconciliation/reports", Analyst);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var reports = await list.Content.ReadFromJsonAsync<List<ReconciliationReportSummaryDto>>(Ct);
        var summary = reports!.Should().ContainSingle(report => report.RunId == runId).Subject;
        summary.Status.Should().Be("Completed");
        summary.DeliveriesChecked.Should().Be(4);
        summary.DocumentsChecked.Should().Be(2);

        using var one = await SendAsync(HttpMethod.Get, $"/api/reconciliation/reports/{summary.Id}", Operator);
        one.StatusCode.Should().Be(HttpStatusCode.OK);
        var report = await one.Content.ReadFromJsonAsync<ReconciliationReportDto>(Ct);
        report!.LeftoverCount.Should().Be(report.Leftovers.Count);
        report.Leftovers.Should().Contain(leftover =>
            leftover.Kind == "DeliveryOverdue" && leftover.Reference == "CTR-1042",
            "the seeded Moose Jaw to Vancouver delivery was planned for 2026-11-18 and nobody confirmed it");
        report.Leftovers.Should().ContainSingle(leftover => leftover.Kind == "StuckDocument")
            .Which.EntityId.Should().Be(stuck);
    }

    [Fact]
    public async Task The_fail_step_records_the_reason_and_the_API_shows_it()
    {
        var function = CreateFunction();
        var runId = $"test-{Guid.NewGuid():D}";

        var failed = await function.HandleAsync(
            new ReconcileRequest { Action = "fail", RunId = runId, Error = "States.TaskFailed", Cause = "The ledger scan timed out." },
            new FakeLambdaContext("settledesk-reconcile"));

        failed.Status.Should().Be("Failed");
        using var list = await SendAsync(HttpMethod.Get, "/api/reconciliation/reports", Analyst);
        var reports = await list.Content.ReadFromJsonAsync<List<ReconciliationReportSummaryDto>>(Ct);
        reports!.Single(report => report.RunId == runId).FailureReason
            .Should().Be("States.TaskFailed: The ledger scan timed out.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("compare")]
    public async Task An_unknown_action_is_an_error_the_state_machine_can_catch(string? action)
    {
        var function = CreateFunction();

        var act = () => function.HandleAsync(
            new ReconcileRequest { Action = action, RunId = "test-run" }, new FakeLambdaContext("settledesk-reconcile"));

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task The_reports_are_for_the_analyst_and_the_operator_only()
    {
        using var anonymous = await SendAsync(HttpMethod.Get, "/api/reconciliation/reports", email: null);
        using var broker = await SendAsync(HttpMethod.Get, "/api/reconciliation/reports", Broker);
        using var missing = await SendAsync(HttpMethod.Get, $"/api/reconciliation/reports/{Guid.NewGuid()}", Analyst);

        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        broker.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Run_now_needs_the_operator_and_an_idempotency_key_and_starts_one_run_per_key()
    {
        var key = Guid.NewGuid();

        using var analyst = await SendAsync(HttpMethod.Post, "/api/admin/reconciliation/run", Analyst, key);
        using var noKey = await SendAsync(HttpMethod.Post, "/api/admin/reconciliation/run", Operator);
        using var first = await SendAsync(HttpMethod.Post, "/api/admin/reconciliation/run", Operator, key);
        using var second = await SendAsync(HttpMethod.Post, "/api/admin/reconciliation/run", Operator, key);

        analyst.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        noKey.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.OK);
        (await first.Content.ReadFromJsonAsync<ReconciliationRunResultDto>(Ct))
            .Should().Be(new ReconciliationRunResultDto($"manual-{key:D}", $"arn:test:execution:manual-{key:D}", AlreadyRun: false));
        (await second.Content.ReadFromJsonAsync<ReconciliationRunResultDto>(Ct))!.AlreadyRun.Should().BeTrue();
        _trigger.Started.Should().ContainSingle().Which.Should().Be(key);
    }

    [Fact]
    public async Task Run_now_says_so_when_no_state_machine_is_set_up()
    {
        _trigger.Configured = false;

        using var response = await SendAsync(HttpMethod.Post, "/api/admin/reconciliation/run", Operator, Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("Reconciliation:StateMachineArn is not set");
    }

    [Fact]
    public async Task The_token_is_also_read_from_the_header_CloudFront_leaves_alone()
    {
        using var login = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Analyst, SqlServerFixture.SeedPassword), Ct);
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>(Ct))!.AccessToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/reconciliation/reports");
        // What the API sees behind CloudFront: Authorization is CloudFront's signature.
        request.Headers.TryAddWithoutValidation("Authorization", "AWS4-HMAC-SHA256 Credential=EXAMPLE/20261210/ca-central-1/lambda/aws4_request");
        request.Headers.Add("X-SettleDesk-Authorization", $"Bearer {token}");

        using var response = await _client.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static LedgerItem Item(Guid documentId, LedgerStatus status) => new()
    {
        DocumentId = documentId,
        SubmissionId = Guid.NewGuid(),
        Status = status,
        Bucket = "settledesk-documents",
        StorageKey = $"incoming/{documentId:D}.pdf",
        UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-5),
    };

    private sealed class FakeLedgerScan : ILedgerScan
    {
        public List<LedgerItem> Items { get; } = [];

        public Task<IReadOnlyList<LedgerItem>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<LedgerItem>>(Items);
    }

    private sealed class FakeTrigger : IReconciliationTrigger
    {
        public bool Configured { get; set; } = true;

        public List<Guid> Started { get; } = [];

        public Task<ReconciliationRunResultDto> StartAsync(Guid runId, CancellationToken cancellationToken)
        {
            if (!Configured)
            {
                throw new ReconciliationNotConfiguredException();
            }

            var already = Started.Contains(runId);
            if (!already)
            {
                Started.Add(runId);
            }

            return Task.FromResult(new ReconciliationRunResultDto($"manual-{runId:D}", $"arn:test:execution:manual-{runId:D}", already));
        }
    }
}

public sealed class ReconciliationConfigTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_state_machine_reconciles_then_reports_and_records_a_failure_before_it_fails()
    {
        var path = Path.Combine(Samples.RepositoryRoot, "infra", "statemachine", "reconcile.asl.json");
        using var definition = JsonDocument.Parse(File.ReadAllText(path));
        var states = definition.RootElement.GetProperty("States");

        definition.RootElement.GetProperty("StartAt").GetString().Should().Be("Reconcile");
        states.GetProperty("Reconcile").GetProperty("Next").GetString().Should().Be("Report");
        states.GetProperty("Report").GetProperty("End").GetBoolean().Should().BeTrue();
        states.GetProperty("RecordFailure").GetProperty("Next").GetString().Should().Be("Failed");
        states.GetProperty("Failed").GetProperty("Type").GetString().Should().Be("Fail");
        foreach (var name in new[] { "Reconcile", "Report" })
        {
            var state = states.GetProperty(name);
            state.GetProperty("Resource").GetString().Should().Be("${reconcile_function_arn}", "bootstrap and Terraform fill in the function");
            state.GetProperty("Retry")[0].GetProperty("MaxAttempts").GetInt32().Should().Be(2);
            state.GetProperty("Catch")[0].GetProperty("Next").GetString().Should().Be("RecordFailure");
            state.GetProperty("Parameters").GetProperty("runId.$").GetString().Should().Be("$$.Execution.Name");
        }

        // The actions the definition sends are the actions the function knows.
        new[] { "Reconcile", "Report", "RecordFailure" }
            .Select(name => states.GetProperty(name).GetProperty("Parameters").GetProperty("action").GetString())
            .Should().Equal("reconcile", "report", "fail");
    }

    [Fact]
    public void The_reconciliation_policy_reads_its_three_settings()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reconciliation:ReleaseAfterHours"] = "12",
                ["Reconciliation:DeliveryOverdueAfterDays"] = "1",
                ["Reconciliation:StuckAfterMinutes"] = "nonsense",
            })
            .Build();

        var policy = Startup.PolicyFrom(configuration);

        policy.ReleaseAfter.Should().Be(TimeSpan.FromHours(12));
        policy.DeliveryOverdueAfterDays.Should().Be(1);
        policy.StuckAfter.Should().Be(new ReconciliationPolicy().StuckAfter);
    }

    [Fact]
    public async Task Without_a_prefix_no_secret_is_read()
    {
        var secrets = await SsmSecrets.LoadAsync(new ConfigurationBuilder().Build(), Ct);

        secrets.Should().BeEmpty();
    }

    [Fact]
    public async Task Secrets_under_the_prefix_become_configuration_values()
    {
        var client = Substitute.For<IAmazonSimpleSystemsManagement>();
        client.GetParametersByPathAsync(Arg.Is<GetParametersByPathRequest>(r => r.NextToken == null), Arg.Any<CancellationToken>())
            .Returns(new GetParametersByPathResponse
            {
                Parameters = [new Parameter { Name = "/settledesk/jwt-signing-key", Value = "k" }],
                NextToken = "page-2",
            });
        client.GetParametersByPathAsync(Arg.Is<GetParametersByPathRequest>(r => r.NextToken == "page-2"), Arg.Any<CancellationToken>())
            .Returns(new GetParametersByPathResponse
            {
                Parameters =
                [
                    new Parameter { Name = "/settledesk/seed-user-password", Value = "p" },
                    new Parameter { Name = "/settledesk/something-else", Value = "ignored" },
                ],
            });

        var secrets = await SsmSecrets.LoadAsync(client, "/settledesk/", Ct);

        secrets.Should().BeEquivalentTo(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = "k",
            ["Seed:UserPassword"] = "p",
        });
        await client.Received(2).GetParametersByPathAsync(
            Arg.Is<GetParametersByPathRequest>(r => r.Path == "/settledesk" && r.WithDecryption == true), Arg.Any<CancellationToken>());
    }
}
