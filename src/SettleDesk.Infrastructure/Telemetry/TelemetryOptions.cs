using Microsoft.Extensions.Configuration;

namespace SettleDesk.Infrastructure.Telemetry;

public enum MetricsProvider
{
    /// <summary>Record to the meter, export nowhere. The default, so tests and a bare host push nothing.</summary>
    None = 0,

    /// <summary>Push OpenTelemetry metrics over OTLP/HTTP (Prometheus locally).</summary>
    Otlp = 1,

    /// <summary>Write CloudWatch Embedded Metric Format lines to standard output (Lambda in AWS).</summary>
    Emf = 2,
}

/// <summary>
/// <c>Metrics:Provider</c> (None, Otlp, Emf), <c>Metrics:OtlpEndpoint</c> (the full URL of the
/// OTLP metrics receiver) and <c>Tracing:OtlpEndpoint</c> (the full URL of the OTLP traces
/// receiver; empty means no traces are exported).
/// </summary>
public sealed record TelemetryOptions
{
    public MetricsProvider MetricsProvider { get; init; }

    public Uri? MetricsEndpoint { get; init; }

    public Uri? TracesEndpoint { get; init; }

    public static TelemetryOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var providerSetting = configuration["Metrics:Provider"];
        var provider = MetricsProvider.None;
        if (!string.IsNullOrWhiteSpace(providerSetting) && !Enum.TryParse(providerSetting, ignoreCase: true, out provider))
        {
            throw new InvalidOperationException($"Metrics:Provider '{providerSetting}' is not valid. Use None, Otlp or Emf.");
        }

        var metricsEndpoint = Endpoint(configuration, "Metrics:OtlpEndpoint");
        if (provider == MetricsProvider.Otlp && metricsEndpoint is null)
        {
            throw new InvalidOperationException("Metrics:Provider is Otlp but Metrics:OtlpEndpoint is not set.");
        }

        return new TelemetryOptions
        {
            MetricsProvider = provider,
            MetricsEndpoint = metricsEndpoint,
            TracesEndpoint = Endpoint(configuration, "Tracing:OtlpEndpoint"),
        };
    }

    private static Uri? Endpoint(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            ? uri
            : throw new InvalidOperationException($"{key} '{value}' is not an absolute URL.");
    }
}
