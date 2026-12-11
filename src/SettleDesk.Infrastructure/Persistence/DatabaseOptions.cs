using Microsoft.Extensions.Configuration;

namespace SettleDesk.Infrastructure.Persistence;

/// <summary>
/// Which database the host talks to. Postgres with a Dsql endpoint is Aurora DSQL (IAM
/// authentication, no connection string); Postgres without one is plain PostgreSQL.
/// </summary>
public sealed record DatabaseOptions(DatabaseProvider Provider, string? ConnectionString, string? DsqlEndpoint)
{
    public bool IsDsql => Provider == DatabaseProvider.Postgres && DsqlEndpoint is not null;

    public static DatabaseOptions FromConfiguration(IConfiguration configuration)
    {
        var providerSetting = configuration["Database:Provider"] ?? nameof(DatabaseProvider.SqlServer);
        if (!Enum.TryParse<DatabaseProvider>(providerSetting, ignoreCase: true, out var provider)
            || !Enum.IsDefined(provider))
        {
            throw new InvalidOperationException(
                $"Database:Provider '{providerSetting}' is not valid. Use SqlServer or Postgres.");
        }

        var connectionString = NullIfBlank(configuration["Database:ConnectionString"]);
        var dsqlEndpoint = NullIfBlank(configuration["Database:Dsql:Endpoint"]);
        if (dsqlEndpoint is not null && provider != DatabaseProvider.Postgres)
        {
            throw new InvalidOperationException("Database:Dsql:Endpoint needs Database:Provider = Postgres.");
        }

        if (connectionString is null && dsqlEndpoint is null)
        {
            throw new InvalidOperationException("Database:ConnectionString is required.");
        }

        return new DatabaseOptions(provider, connectionString, dsqlEndpoint);
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
