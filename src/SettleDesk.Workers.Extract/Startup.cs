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

namespace SettleDesk.Workers.Extract;

/// <summary>Composition root of the extract worker. Configuration comes from environment variables only.</summary>
public static class Startup
{
    public static ServiceProvider BuildServices()
    {
        // In AWS the Claude key comes from SSM Parameter Store (Secrets:SsmPrefix). Locally
        // the prefix is empty and nothing is read.
        var environment = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var secrets = SettleDesk.Infrastructure.Configuration.SsmSecrets.LoadAsync(environment).GetAwaiter().GetResult();
        return BuildServices(new ConfigurationBuilder().AddEnvironmentVariables().AddInMemoryCollection(secrets).Build());
    }

    public static ServiceProvider BuildServices(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        AddExtractWorker(services, configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>Everything the worker needs. Tests call this and then replace what they fake.</summary>
    public static IServiceCollection AddExtractWorker(IServiceCollection services, IConfiguration configuration)
    {
        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("service", "worker-extract")
            .WriteTo.Console(new RenderedCompactJsonFormatter())
            .CreateLogger();

        services.AddLogging(logging => logging.ClearProviders().AddSerilog(logger, dispose: true));
        services.AddSingleton(TimeProvider.System);
        services.AddWorkerTelemetry(configuration, "worker-extract");
        services.AddApplication();
        services.AddExtractStage(new PipelineOptions
        {
            MaxReceiveCount = int.TryParse(
                configuration["Pipeline:MaxReceiveCount"], NumberStyles.None, CultureInfo.InvariantCulture, out var maxReceiveCount)
                ? maxReceiveCount
                : new PipelineOptions().MaxReceiveCount,
        });
        services.AddPipelineInfrastructure(configuration);
        services.AddDocumentExtraction(configuration);
        return services;
    }
}
