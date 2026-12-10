using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SettleDesk.Application.Observability;

namespace SettleDesk.Infrastructure.Telemetry;

/// <summary>
/// Telemetry of a Lambda worker. There is no host and nothing scrapes a function, so the
/// worker pushes and flushes at the end of every invocation.
/// </summary>
public static class WorkerTelemetry
{
    public const string ActivitySourceName = "SettleDesk.Workers";

    private const int FlushTimeoutMilliseconds = 3000;

    private static readonly ActivitySource Source = new(ActivitySourceName);

    /// <summary>
    /// Registers <see cref="IMetrics"/> for the provider in <c>Metrics:Provider</c> and, when
    /// <c>Tracing:OtlpEndpoint</c> is set, exports the worker's spans.
    /// </summary>
    public static IServiceCollection AddWorkerTelemetry(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        var options = TelemetryOptions.FromConfiguration(configuration);

        // One series per execution environment: two warm copies of a function must not write to the same counter.
        var instanceId = Guid.NewGuid().ToString("N");
        void Resource(ResourceBuilder resource) => resource.AddService(serviceName, serviceInstanceId: instanceId);

        TracerProvider? tracerProvider = null;
        if (options.TracesEndpoint is { } tracesEndpoint)
        {
            tracerProvider = Sdk.CreateTracerProviderBuilder()
                .ConfigureResource(Resource)
                .AddSource(ActivitySourceName)
                .AddSqlClientInstrumentation()
                .AddOtlpExporter(exporter =>
                {
                    exporter.Endpoint = tracesEndpoint;
                    exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                })
                .Build();
        }

        switch (options.MetricsProvider)
        {
            case MetricsProvider.Otlp:
                var meterProvider = Sdk.CreateMeterProviderBuilder()
                    .ConfigureResource(Resource)
                    .AddMeter(MeterMetrics.MeterName)
                    .AddSqlClientInstrumentation()
                    .AddOtlpExporter((exporter, reader) =>
                    {
                        exporter.Endpoint = options.MetricsEndpoint!;
                        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;

                        // Prometheus keeps cumulative counters. rate() handles the reset of a cold start.
                        reader.TemporalityPreference = MetricReaderTemporalityPreference.Cumulative;
                    })
                    .Build();
                services.AddSingleton<IMetrics>(new MeterMetrics(() =>
                {
                    meterProvider.ForceFlush(FlushTimeoutMilliseconds);
                    tracerProvider?.ForceFlush(FlushTimeoutMilliseconds);
                }));
                break;
            case MetricsProvider.Emf:
                services.AddSingleton<IMetrics>(new EmfMetrics(serviceName, Console.Out, TimeProvider.System));
                break;
            default:
                services.AddSingleton<IMetrics>(new MeterMetrics(() => tracerProvider?.ForceFlush(FlushTimeoutMilliseconds)));
                break;
        }

        return services;
    }

    /// <summary>
    /// Starts the activity of one message, so every log line of it carries a trace id.
    /// <paramref name="traceParent"/> continues the trace of the stage before.
    /// </summary>
    public static Activity StartMessage(string name, string? traceParent = null)
    {
        ActivityContext.TryParse(traceParent, null, out var parent);
        var activity = Source.StartActivity(name, ActivityKind.Consumer, parent);
        if (activity is not null)
        {
            return activity;
        }

        // Nobody is exporting traces. The activity still gives the logs their trace id.
        activity = new Activity(name);
        if (parent != default)
        {
            activity.SetParentId(parent.TraceId, parent.SpanId, parent.TraceFlags);
        }

        return activity.Start();
    }
}
