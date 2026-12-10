using SettleDesk.Infrastructure.Persistence;

namespace SettleDesk.Api;

/// <summary>
/// The <c>--migrate</c> mode: apply migrations, seed when enabled, then exit. Compose runs it as a
/// one-shot container before the API starts, so the API itself never changes the schema.
/// </summary>
internal static class DatabaseCommand
{
    public const string MigrateArgument = "--migrate";

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();

        await initializer.MigrateAsync(cancellationToken);

        if (configuration.GetValue("Seed:Enabled", false))
        {
            var password = configuration["Seed:UserPassword"];
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException("Seed:UserPassword is required when Seed:Enabled is true.");
            }

            await initializer.SeedAsync(password, cancellationToken);
        }
    }
}
