using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SettleDesk.Application.Auth;
using SettleDesk.Application.Trade;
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
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        return services;
    }
}
