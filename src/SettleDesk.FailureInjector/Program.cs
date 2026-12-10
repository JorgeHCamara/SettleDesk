using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Application.Operations;
using SettleDesk.FailureInjector;
using SettleDesk.Infrastructure;

// The practice-failure service. It is reached through Traefik at /lab-api, which checks the
// caller's token against the API first and passes the role on in X-User-Role. The service has
// no published port of its own.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("service", "failure-injector")
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

if (!DependencyInjection.LabEnabled(builder.Configuration))
{
    throw new InvalidOperationException("The failure injector only runs with Lab:Enabled=true. It is a local practice tool.");
}

builder.Services.AddPipelineInfrastructure(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<OperatorActions>();
builder.Services.AddScoped<LabService>();
builder.Services.AddSingleton<TrafficState>();
builder.Services.AddHostedService<TrafficGenerator>();
builder.Services.AddHttpClient(TrafficGenerator.ClientName, client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Lab:ApiBaseUrl"] ?? "http://api:8080");
    client.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler();
app.MapHealthChecks("/health/live");
app.MapLabEndpoints();

app.Run();
