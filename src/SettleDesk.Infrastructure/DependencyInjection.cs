using System.Globalization;
using Amazon.AuroraDsql.EntityFrameworkCore.Extensions;
using Anthropic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Operations;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Reconciliation;
using SettleDesk.Application.Settlement;
using SettleDesk.Application.Submissions;
using SettleDesk.Application.Trade;
using SettleDesk.Domain.Settlement;
using SettleDesk.Infrastructure.Aws;
using SettleDesk.Infrastructure.Extraction;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Persistence.Postgres;
using SettleDesk.Infrastructure.Persistence.Stores;
using SettleDesk.Infrastructure.Security;

namespace SettleDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var database = DatabaseOptions.FromConfiguration(configuration);
        services.AddSingleton(database);
        if (database.IsDsql)
        {
            // Aurora DSQL: the official connector signs in with the function's IAM role (a fresh
            // token per connection) and the official EF Core adapter drops what DSQL does not
            // accept (isolation levels, savepoints, table locks) and retries concurrency conflicts.
            services.AddDsqlDataSource(database.DsqlEndpoint!, dsql => dsql.Region = AwsOptions.FromConfiguration(configuration).Region);
        }

        services.AddDbContext<SettleDeskDbContext>((provider, options) =>
        {
            switch (database.Provider)
            {
                case DatabaseProvider.SqlServer:
                    options.UseSqlServer(database.ConnectionString!, sql => sql.EnableRetryOnFailure());
                    break;
                case DatabaseProvider.Postgres when database.IsDsql:
                    options.UseDsql(provider);
                    options.AddInterceptors(new ReferenceGuardInterceptor());
                    break;
                case DatabaseProvider.Postgres:
                    options.UseNpgsql(database.ConnectionString!, npgsql => npgsql.EnableRetryOnFailure());
                    options.AddInterceptors(new ReferenceGuardInterceptor());
                    break;
                default:
                    throw new NotSupportedException($"Database:Provider '{database.Provider}' is not supported.");
            }
        });

        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<IReconciliationReportStore, ReconciliationReportStore>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IContractReadStore, ContractReadStore>();
        services.AddScoped<IDeliveryReadStore, DeliveryReadStore>();
        services.AddScoped<ISubmissionRepository, SubmissionRepository>();
        services.AddScoped<ISettlementRepository, SettlementRepository>();
        if (LabEnabled(configuration))
        {
            services.AddScoped<SettlementReadStore>();
            services.AddScoped<ISettlementReadStore, SlowSettlementReadStore>();
        }
        else
        {
            services.AddScoped<ISettlementReadStore, SettlementReadStore>();
        }

        services.AddScoped<ISettlementStatistics, SettlementStatisticsStore>();
        services.AddSingleton(MatchingPolicyFrom(configuration));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        return services;
    }

    /// <summary>
    /// Object storage, the ledger and the queue publisher. The SDK clients are created on
    /// first use, so a host that never touches the pipeline needs no AWS credentials.
    /// </summary>
    public static IServiceCollection AddPipelineInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var options = AwsOptions.FromConfiguration(configuration);
        services.AddSingleton(options);
        services.AddSingleton(_ => AwsClientFactory.CreateS3(options));
        services.AddSingleton(_ => AwsClientFactory.CreateSqs(options));
        services.AddSingleton(_ => AwsClientFactory.CreateDynamoDb(options));
        services.AddSingleton<IDocumentStore, S3DocumentStore>();
        services.AddSingleton<ILedger, DynamoDbLedger>();
        services.AddSingleton<IIdempotencyStore, DynamoDbIdempotencyStore>();
        services.AddSingleton<IExtractionPublisher, SqsExtractionPublisher>();
        services.AddSingleton<IQueueStatistics, SqsQueueStatistics>();
        services.AddSingleton<DynamoDbLedgerStatistics>();
        services.AddSingleton<ILedgerStatistics>(provider => provider.GetRequiredService<DynamoDbLedgerStatistics>());
        services.AddSingleton<ILedgerScan>(provider => provider.GetRequiredService<DynamoDbLedgerStatistics>());
        services.AddSingleton(_ => AwsClientFactory.CreateStepFunctions(options));
        services.AddSingleton<IReconciliationTrigger, StepFunctionsReconciliationTrigger>();
        services.AddSingleton<IPipelineQueues, SqsPipelineQueues>();

        if (LabEnabled(configuration))
        {
            // Practice failures: the flags live in DynamoDB so the functions see them too.
            services.AddSingleton<ILabFlagStore, DynamoDbLabFlagStore>();
            services.AddSingleton<ILabFlags, CachedLabFlags>();
            services.AddSingleton(_ => AwsClientFactory.CreateLambda(options));
            services.AddSingleton<IConsumerControl, LambdaConsumerControl>();
        }

        return services;
    }

    /// <summary>
    /// What the reconcile function needs on top of <see cref="AddInfrastructure"/> and
    /// <see cref="AddPipelineInfrastructure"/>: the reader of everything a run compares.
    /// </summary>
    public static IServiceCollection AddReconciliationSource(this IServiceCollection services)
    {
        services.AddScoped<IReconciliationSource, ReconciliationSource>();
        return services;
    }

    /// <summary>Lab:Enabled. Off unless set, so nothing of the lab runs in AWS by accident.</summary>
    public static bool LabEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["Lab:Enabled"], out var enabled) && enabled;

    /// <summary>Registers the <see cref="IDocumentExtractor"/> chosen by Extraction:Provider.</summary>
    public static IServiceCollection AddDocumentExtraction(this IServiceCollection services, IConfiguration configuration)
    {
        var providerSetting = configuration["Extraction:Provider"] ?? nameof(ExtractionProvider.Deterministic);
        if (!Enum.TryParse<ExtractionProvider>(providerSetting, ignoreCase: true, out var provider))
        {
            throw new InvalidOperationException(
                $"Extraction:Provider '{providerSetting}' is not valid. Use Deterministic or Claude.");
        }

        services.AddSingleton<IPdfTextReader, PdfPigTextReader>();
        if (provider == ExtractionProvider.Claude)
        {
            var claude = ClaudeExtractionOptions.FromConfiguration(configuration);
            services.AddSingleton(claude);
            services.AddSingleton(_ => new AnthropicClient
            {
                // Checked on first use, so a host that is only configured for Claude still starts.
                ApiKey = claude.ApiKey ?? throw new InvalidOperationException(
                    "Extraction:Provider is Claude but ANTHROPIC_API_KEY is not set."),
            });
            services.AddSingleton<IDocumentExtractor, ClaudeDocumentExtractor>();
            return services;
        }

        services.AddSingleton<IDocumentExtractor, DeterministicDocumentExtractor>();
        return services;
    }

    /// <summary>Matching:TolerancePercent and Matching:DateWindowDays, with the defaults of <see cref="MatchingPolicy"/>.</summary>
    private static MatchingPolicy MatchingPolicyFrom(IConfiguration configuration)
    {
        var defaults = new MatchingPolicy();
        var tolerance = defaults.TolerancePercent;
        if (configuration["Matching:TolerancePercent"] is { Length: > 0 } toleranceSetting
            && (!decimal.TryParse(toleranceSetting, NumberStyles.Number, CultureInfo.InvariantCulture, out tolerance) || tolerance < 0))
        {
            throw new InvalidOperationException($"Matching:TolerancePercent '{toleranceSetting}' is not a non-negative number.");
        }

        var window = defaults.DateWindowDays;
        if (configuration["Matching:DateWindowDays"] is { Length: > 0 } windowSetting
            && (!int.TryParse(windowSetting, NumberStyles.None, CultureInfo.InvariantCulture, out window)))
        {
            throw new InvalidOperationException($"Matching:DateWindowDays '{windowSetting}' is not a whole number of days.");
        }

        return new MatchingPolicy { TolerancePercent = tolerance, DateWindowDays = window };
    }
}
