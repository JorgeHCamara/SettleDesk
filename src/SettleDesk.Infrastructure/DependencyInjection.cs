using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Documents;
using SettleDesk.Application.Extraction;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Submissions;
using SettleDesk.Application.Trade;
using SettleDesk.Infrastructure.Aws;
using SettleDesk.Infrastructure.Extraction;
using SettleDesk.Infrastructure.Persistence;
using SettleDesk.Infrastructure.Persistence.Stores;
using SettleDesk.Infrastructure.Security;

namespace SettleDesk.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var providerSetting = configuration["Database:Provider"] ?? nameof(DatabaseProvider.SqlServer);
        if (!Enum.TryParse<DatabaseProvider>(providerSetting, ignoreCase: true, out var provider))
        {
            throw new InvalidOperationException(
                $"Database:Provider '{providerSetting}' is not valid. Use SqlServer or Postgres.");
        }

        var connectionString = configuration["Database:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Database:ConnectionString is required.");
        }

        services.AddDbContext<SettleDeskDbContext>(options =>
        {
            switch (provider)
            {
                case DatabaseProvider.SqlServer:
                    options.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());
                    break;
                default:
                    // The Postgres provider and its own migration set arrive with the
                    // Aurora DSQL work in Phase 6 (docs/DECISIONS.md, ADR-0010).
                    throw new NotSupportedException(
                        "Database:Provider 'Postgres' is not available yet. It is added with Aurora DSQL in Phase 6.");
            }
        });

        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IContractReadStore, ContractReadStore>();
        services.AddScoped<IDeliveryReadStore, DeliveryReadStore>();
        services.AddScoped<ISubmissionRepository, SubmissionRepository>();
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
        services.AddSingleton<IExtractionPublisher, SqsExtractionPublisher>();
        return services;
    }

    /// <summary>Registers the <see cref="IDocumentExtractor"/> chosen by Extraction:Provider.</summary>
    public static IServiceCollection AddDocumentExtraction(this IServiceCollection services, IConfiguration configuration)
    {
        var providerSetting = configuration["Extraction:Provider"] ?? nameof(ExtractionProvider.Deterministic);
        if (!Enum.TryParse<ExtractionProvider>(providerSetting, ignoreCase: true, out var provider))
        {
            throw new InvalidOperationException(
                $"Extraction:Provider '{providerSetting}' is not valid. Use Deterministic or Claude.");
        }

        if (provider == ExtractionProvider.Claude)
        {
            // The Claude extractor arrives in Phase 3, behind the same interface.
            throw new NotSupportedException(
                "Extraction:Provider 'Claude' is not available yet. It is added in Phase 3. Use Deterministic.");
        }

        services.AddSingleton<IPdfTextReader, PdfPigTextReader>();
        services.AddSingleton<IDocumentExtractor, DeterministicDocumentExtractor>();
        return services;
    }
}
