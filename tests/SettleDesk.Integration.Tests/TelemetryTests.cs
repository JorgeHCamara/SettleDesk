using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Observability;
using SettleDesk.Application.Processing;
using SettleDesk.Domain.Processing;
using SettleDesk.Infrastructure.Telemetry;
using SettleDesk.Testing;

namespace SettleDesk.Integration.Tests;

public sealed class TelemetryTests
{
    private static IConfiguration Configuration(params (string Key, string? Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();

    [Fact]
    public void An_EMF_line_is_one_JSON_object_CloudWatch_can_turn_into_a_metric()
    {
        using var output = new StringWriter();
        var metrics = new EmfMetrics("worker-match", output, new FixedTimeProvider(new DateTimeOffset(2026, 11, 18, 14, 0, 0, TimeSpan.Zero)));

        metrics.IdempotencyRejected(ProcessingStage.Match);

        var line = output.ToString().TrimEnd('\r', '\n');
        line.Should().NotContain("\n", "EMF is one line per measurement");
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        var aws = root.GetProperty("_aws");
        aws.GetProperty("Timestamp").GetInt64().Should().Be(1795010400000);
        var directive = aws.GetProperty("CloudWatchMetrics")[0];
        directive.GetProperty("Namespace").GetString().Should().Be("SettleDesk");
        directive.GetProperty("Dimensions")[0].EnumerateArray().Select(d => d.GetString()).Should().Equal("service", "stage");
        directive.GetProperty("Metrics")[0].GetProperty("Name").GetString().Should().Be("settledesk_idempotency_rejections_total");
        directive.GetProperty("Metrics")[0].GetProperty("Unit").GetString().Should().Be("Count");
        root.GetProperty("service").GetString().Should().Be("worker-match");
        root.GetProperty("stage").GetString().Should().Be("Match");
        root.GetProperty("settledesk_idempotency_rejections_total").GetInt64().Should().Be(1);
    }

    [Fact]
    public void An_EMF_duration_is_in_seconds_with_stage_and_outcome_dimensions()
    {
        using var output = new StringWriter();
        var metrics = new EmfMetrics("worker-extract", output, TimeProvider.System);

        metrics.StageFinished(ProcessingStage.Extract, PipelineMetrics.OutcomeFailed, TimeSpan.FromMilliseconds(1500));

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.Should().HaveCount(2, "one line for the failed counter and one for the duration");
        using var duration = JsonDocument.Parse(lines[1]);
        var directive = duration.RootElement.GetProperty("_aws").GetProperty("CloudWatchMetrics")[0];
        directive.GetProperty("Metrics")[0].GetProperty("Unit").GetString().Should().Be("Seconds");
        directive.GetProperty("Dimensions")[0].EnumerateArray().Select(d => d.GetString()).Should().Equal("service", "stage", "outcome");
        duration.RootElement.GetProperty(PipelineMetricNames.StageDuration).GetDouble().Should().Be(1.5);
        duration.RootElement.GetProperty("outcome").GetString().Should().Be("failed");
    }

    [Fact]
    public void Without_settings_nothing_is_exported()
    {
        var options = TelemetryOptions.FromConfiguration(Configuration());

        options.MetricsProvider.Should().Be(MetricsProvider.None);
        options.MetricsEndpoint.Should().BeNull();
        options.TracesEndpoint.Should().BeNull();
    }

    [Fact]
    public void Otlp_needs_an_endpoint_and_an_unknown_provider_is_refused()
    {
        var missing = () => TelemetryOptions.FromConfiguration(Configuration(("Metrics:Provider", "Otlp")));
        var unknown = () => TelemetryOptions.FromConfiguration(Configuration(("Metrics:Provider", "Statsd")));
        var relative = () => TelemetryOptions.FromConfiguration(Configuration(("Tracing:OtlpEndpoint", "tempo/v1/traces")));

        missing.Should().Throw<InvalidOperationException>().WithMessage("*Metrics:OtlpEndpoint*");
        unknown.Should().Throw<InvalidOperationException>().WithMessage("*None, Otlp or Emf*");
        relative.Should().Throw<InvalidOperationException>().WithMessage("*absolute URL*");
    }

    [Theory]
    [InlineData(null, typeof(MeterMetrics))]
    [InlineData("Emf", typeof(EmfMetrics))]
    [InlineData("Otlp", typeof(MeterMetrics))]
    public void A_worker_gets_the_metrics_of_its_provider(string? provider, Type expected)
    {
        var services = new ServiceCollection();

        // Nothing listens on this port. Building the exporter must not connect, and a failed flush must not throw.
        services.AddWorkerTelemetry(
            Configuration(("Metrics:Provider", provider), ("Metrics:OtlpEndpoint", "http://127.0.0.1:9/api/v1/otlp/v1/metrics")),
            "worker-test");
        using var provider1 = services.BuildServiceProvider();
        var metrics = provider1.GetRequiredService<IMetrics>();

        metrics.Should().BeOfType(expected);
        metrics.IdempotencyRejected(ProcessingStage.Extract);
        metrics.Invoking(m => m.Flush()).Should().NotThrow();
    }

    [Fact]
    public void A_message_activity_continues_the_trace_it_is_given_and_starts_one_otherwise()
    {
        using var first = WorkerTelemetry.StartMessage("extract");
        first.Stop();
        using var second = WorkerTelemetry.StartMessage("match", first.Id);
        var secondTrace = second.TraceId;
        second.Stop();
        using var alone = WorkerTelemetry.StartMessage("match", "not-a-traceparent");

        first.TraceId.ToString().Should().HaveLength(32).And.NotBe(new string('0', 32));
        secondTrace.Should().Be(first.TraceId, "matching continues the trace of the extraction");
        second.ParentSpanId.Should().Be(first.SpanId);
        alone.TraceId.Should().NotBe(first.TraceId);
    }
}
