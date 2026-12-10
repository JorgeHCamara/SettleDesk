using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Api;
using SettleDesk.Api.Auth;
using SettleDesk.Api.Endpoints;
using SettleDesk.Application;
using SettleDesk.Application.Auth;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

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
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthConstants.AnyRolePolicy, policy => policy.RequireRole(AuthConstants.AllRoles));

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<SettleDeskDbContext>("database", tags: [HealthEndpoints.ReadyTag]);

var app = builder.Build();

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
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapOpenApi("/api/openapi/{documentName}.json").AllowAnonymous();

var api = app.MapGroup("/api");
api.MapAuthEndpoints();
api.MapTradeEndpoints();
api.MapSubmissionEndpoints();
api.MapSettlementEndpoints();

app.Run();
