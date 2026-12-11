using Amazon.Lambda.Core;
using Amazon.Lambda.RuntimeSupport;
using SettleDesk.Infrastructure.Persistence;

namespace SettleDesk.Api;

/// <summary>
/// The <c>--migrate</c> mode: apply migrations, seed when enabled, then exit. Compose runs it as a
/// one-shot container before the API starts, so the API itself never changes the schema.
/// </summary>
internal static class DatabaseCommand
{
    public const string MigrateArgument = "--migrate";

    /// <summary>True in the migrate function: SettleDesk:Mode = Migrate inside the Lambda runtime.</summary>
    public static bool IsMigrateFunction(IConfiguration configuration) =>
        string.Equals(configuration["SettleDesk:Mode"], "Migrate", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AWS_LAMBDA_RUNTIME_API"));

    /// <summary>
    /// Serves Lambda invocations: each one runs the migrations and the seed and answers a
    /// small JSON document. A failure is the invocation's error, so the deploy workflow stops.
    /// </summary>
    public static async Task RunAsLambdaAsync(IServiceProvider services, IConfiguration configuration)
    {
        async Task<Stream> HandleAsync(Stream input, ILambdaContext context)
        {
            using var timeout = new CancellationTokenSource(context.RemainingTime - TimeSpan.FromSeconds(2));
            await RunAsync(services, configuration, timeout.Token);
            return new MemoryStream("{\"migrated\":true}"u8.ToArray());
        }

        using var bootstrap = LambdaBootstrapBuilder.Create((Func<Stream, ILambdaContext, Task<Stream>>)HandleAsync).Build();
        await bootstrap.RunAsync();
    }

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
