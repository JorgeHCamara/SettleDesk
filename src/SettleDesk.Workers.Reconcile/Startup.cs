using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Application;
using SettleDesk.Domain.Reconciliation;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Configuration;
using SettleDesk.Infrastructure.Telemetry;

namespace SettleDesk.Workers.Reconcile;

/// <summary>Composition root of the reconcile worker. Configuration comes from environment variables, secrets from SSM when a prefix is set.</summary>
public static class Startup
{
    public static ServiceProvider BuildServices()
    {
        var environment = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var secrets = SsmSecrets.LoadAsync(environment).GetAwaiter().GetResult();
        return BuildServices(new ConfigurationBuilder().AddEnvironmentVariables().AddInMemoryCollection(secrets).Build());
    }

    public static ServiceProvider BuildServices(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        AddReconcileWorker(services, configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>Everything the worker needs. Tests call this and then replace what they fake.</summary>
    public static IServiceCollection AddReconcileWorker(IServiceCollection services, IConfiguration configuration)
    {
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("service", "worker-reconcile")
            .WriteTo.Console(new RenderedCompactJsonFormatter())
            .CreateLogger();

        services.AddLogging(logging => logging.ClearProviders().AddSerilog(logger, dispose: true));
        services.AddSingleton(TimeProvider.System);
        services.AddWorkerTelemetry(configuration, "worker-reconcile");
        services.AddApplication();
        services.AddReconciliation(PolicyFrom(configuration));
        services.AddInfrastructure(configuration);
        services.AddPipelineInfrastructure(configuration);
        services.AddReconciliationSource();
        return services;
    }

    /// <summary>Reconciliation:ReleaseAfterHours, DeliveryOverdueAfterDays and StuckAfterMinutes; the defaults when unset.</summary>
    public static ReconciliationPolicy PolicyFrom(IConfiguration configuration)
    {
        var defaults = new ReconciliationPolicy();
        return new ReconciliationPolicy
        {
            ReleaseAfter = Positive(configuration["Reconciliation:ReleaseAfterHours"]) is { } hours
                ? TimeSpan.FromHours(hours)
                : defaults.ReleaseAfter,
            DeliveryOverdueAfterDays = Positive(configuration["Reconciliation:DeliveryOverdueAfterDays"]) is { } days
                ? (int)days
                : defaults.DeliveryOverdueAfterDays,
            StuckAfter = Positive(configuration["Reconciliation:StuckAfterMinutes"]) is { } minutes
                ? TimeSpan.FromMinutes(minutes)
                : defaults.StuckAfter,
        };
    }

    private static double? Positive(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
}
