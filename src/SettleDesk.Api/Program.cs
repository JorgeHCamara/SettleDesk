using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Api;
using SettleDesk.Api.Auth;
using SettleDesk.Api.Endpoints;
using SettleDesk.Application;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Observability;
using Amazon.Lambda.AspNetCoreServer.Hosting;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Configuration;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Telemetry;

var builder = WebApplication.CreateBuilder(args);

// Deployed hosts read their secrets from SSM Parameter Store (Secrets:SsmPrefix). Locally the
// prefix is empty and nothing is read.
builder.Configuration.AddInMemoryCollection(await SsmSecrets.LoadAsync(builder.Configuration));

// In AWS the API is a Lambda function behind a function URL. Outside Lambda this line does
// nothing and Kestrel serves the same application.
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("service", "api")
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddPipelineInfrastructure(builder.Configuration);

var jwtOptions = JwtOptions.FromConfiguration(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(jwtOptions.SigningKey),
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            RoleClaimType = AuthConstants.RoleClaim,
            NameClaimType = "name",
        };

        // Behind CloudFront with Origin Access Control the Authorization header carries
        // CloudFront's own signature for the function URL, so the web app also sends the
        // token in X-SettleDesk-Authorization. When that header is there, it is the token.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var alternate = context.Request.Headers[AuthConstants.AlternateAuthorizationHeader].ToString();
                if (alternate.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    context.Token = alternate["Bearer ".Length..].Trim();
                }

                return Task.CompletedTask;
            },
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthConstants.AnyRolePolicy, policy => policy.RequireRole(AuthConstants.AllRoles));

// Metrics are scraped from /metrics. Traces are exported only when Tracing:OtlpEndpoint is set
// (the compose profile "tracing"). ASP.NET Core starts an activity per request either way, so
// every log line carries a trace id.
var telemetry = TelemetryOptions.FromConfiguration(builder.Configuration);
var openTelemetry = builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("api"))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddSqlClientInstrumentation()
        .AddMeter(MeterMetrics.MeterName)
        .AddMeter("Microsoft.EntityFrameworkCore")
        .AddPrometheusExporter());
if (telemetry.TracesEndpoint is { } tracesEndpoint)
{
    openTelemetry.WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation(options => options.Filter = context =>
            !context.Request.Path.StartsWithSegments("/metrics", StringComparison.Ordinal)
            && !context.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal))
        .AddSqlClientInstrumentation()
        .AddOtlpExporter(exporter =>
        {
            exporter.Endpoint = tracesEndpoint;
            exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
        }));
}

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<SettleDeskDbContext>("database", tags: [HealthEndpoints.ReadyTag]);

var app = builder.Build();

if (DatabaseCommand.IsMigrateFunction(app.Configuration))
{
    // The migrate function in AWS: the same package as the API, started with
    // SettleDesk:Mode = Migrate. Each invocation migrates and seeds, and answers what it did.
    await DatabaseCommand.RunAsLambdaAsync(app.Services, app.Configuration);
    return;
}

if (args.Contains(DatabaseCommand.MigrateArgument))
{
    await DatabaseCommand.RunAsync(app.Services, app.Configuration, CancellationToken.None);
    return;
}

if (string.IsNullOrWhiteSpace(app.Configuration["Jwt:SigningKey"]))
{
    app.Logger.LogWarning("Jwt:SigningKey is not set. Using a random development key; tokens expire when the API restarts.");
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging(options => options.GetLevel = (context, _, exception) =>
    exception is not null || context.Response.StatusCode >= 500
        ? Serilog.Events.LogEventLevel.Error
        // Scrapes and container checks arrive every few seconds and say nothing.
        : context.Request.Path.StartsWithSegments("/metrics", StringComparison.Ordinal)
            || context.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal)
            ? Serilog.Events.LogEventLevel.Verbose
            : Serilog.Events.LogEventLevel.Information);
app.UseAuthentication();
app.UseAuthorization();
if (SettleDesk.Infrastructure.DependencyInjection.LabEnabled(app.Configuration))
{
    app.Logger.LogWarning("Lab:Enabled is true: practice failures can be switched on in this API.");
    app.UseLabFaults();
}

app.MapHealthEndpoints();

// Not under /api, so the front door does not route it: only Prometheus, inside the network, reads it.
app.MapPrometheusScrapingEndpoint("/metrics").AllowAnonymous();
app.MapOpenApi("/api/openapi/{documentName}.json").AllowAnonymous();

var api = app.MapGroup("/api");
api.MapAuthEndpoints();
api.MapTradeEndpoints();
api.MapSubmissionEndpoints();
api.MapSettlementEndpoints();
api.MapAdminEndpoints();
api.MapReconciliationEndpoints();

app.Run();
