using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Formatting.Compact;
using SettleDesk.Application;
using SettleDesk.Application.Processing;
using SettleDesk.Infrastructure;
using SettleDesk.Infrastructure.Telemetry;

namespace SettleDesk.Workers.Match;

/// <summary>Composition root of the match worker. Configuration comes from environment variables only.</summary>
public static class Startup
{
    public static ServiceProvider BuildServices() =>
        BuildServices(new ConfigurationBuilder().AddEnvironmentVariables().Build());

    public static ServiceProvider BuildServices(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        AddMatchWorker(services, configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>Everything the worker needs. Tests call this and then replace what they fake.</summary>
    public static IServiceCollection AddMatchWorker(IServiceCollection services, IConfiguration configuration)
    {
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("service", "worker-match")
            .WriteTo.Console(new RenderedCompactJsonFormatter())
            .CreateLogger();

        services.AddLogging(logging => logging.ClearProviders().AddSerilog(logger, dispose: true));
        services.AddSingleton(TimeProvider.System);
        services.AddWorkerTelemetry(configuration, "worker-match");
        services.AddApplication();
        services.AddMatchStage(new PipelineOptions
        {
            MaxReceiveCount = int.TryParse(
                configuration["Pipeline:MaxReceiveCount"], NumberStyles.None, CultureInfo.InvariantCulture, out var maxReceiveCount)
                ? maxReceiveCount
                : new PipelineOptions().MaxReceiveCount,
        });
        services.AddInfrastructure(configuration);
        services.AddPipelineInfrastructure(configuration);
        return services;
    }
}
