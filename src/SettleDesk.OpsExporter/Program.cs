using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Infrastructure;
using SettleDesk.OpsExporter;

// Exposes what cannot be scraped at its source: SQS queue depths, ledger status counts and
// settlement counts, as Prometheus gauges on /metrics.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("service", "ops-exporter")
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddPipelineInfrastructure(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<OpsState>();
builder.Services.AddSingleton<OpsMetrics>();
builder.Services.AddHostedService<OpsCollector>();
builder.Services.AddHealthChecks();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("ops-exporter"))
    .WithMetrics(metrics => metrics.AddMeter(OpsMetrics.MeterName).AddPrometheusExporter());

var app = builder.Build();

// Creates the gauges before the first scrape.
app.Services.GetRequiredService<OpsMetrics>();

app.MapHealthChecks("/health/live");
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();
