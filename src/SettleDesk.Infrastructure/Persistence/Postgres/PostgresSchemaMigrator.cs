using System.Data;
using System.Data.Common;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace SettleDesk.Infrastructure.Persistence.Postgres;

/// <summary>
/// Applies the hand-written PostgreSQL migration set (Persistence/Migrations/Postgres/*.sql).
/// Each statement runs alone, in its own transaction, because Aurora DSQL allows one schema
/// change per transaction and takes no table locks. Every statement can run twice, so a run
/// that stopped half way is finished by running again.
/// </summary>
internal sealed partial class PostgresSchemaMigrator(
    SettleDeskDbContext db,
    DatabaseOptions options,
    ILogger<PostgresSchemaMigrator> logger)
{
    private const string ResourceMarker = ".Persistence.Migrations.Postgres.";
    private const int MaxAttempts = 5;

    public async Task<IReadOnlyList<string>> MigrateAsync(CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await ExecuteAsync(
                connection,
                """CREATE TABLE IF NOT EXISTS schema_migrations ("Version" varchar(64) NOT NULL PRIMARY KEY, "AppliedAt" timestamptz NOT NULL)""",
                cancellationToken);
            var applied = await ReadAppliedAsync(connection, cancellationToken);

            var newlyApplied = new List<string>();
            foreach (var (version, script) in ReadScripts())
            {
                if (applied.Contains(version))
                {
                    continue;
                }

                foreach (var statement in SplitStatements(script, options.IsDsql))
                {
                    await ExecuteAsync(connection, statement, cancellationToken);
                }

                await using var insert = connection.CreateCommand();
                insert.CommandText = """INSERT INTO schema_migrations ("Version", "AppliedAt") VALUES (@version, @at) ON CONFLICT ("Version") DO NOTHING""";
                AddParameter(insert, "version", version);
                AddParameter(insert, "at", DateTimeOffset.UtcNow);
                await insert.ExecuteNonQueryAsync(cancellationToken);
                newlyApplied.Add(version);
                LogApplied(logger, version);
            }

            return newlyApplied;
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }

    /// <summary>The scripts in order. The file name without ".sql" is the version.</summary>
    internal static IReadOnlyList<(string Version, string Script)> ReadScripts()
    {
        var assembly = InfrastructureAssembly.Reference;
        return assembly.GetManifestResourceNames()
            .Where(name => name.Contains(ResourceMarker, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .OrderBy(name => name, StringComparer.Ordinal)
            .Select(name => (
                Version: name[(name.IndexOf(ResourceMarker, StringComparison.Ordinal) + ResourceMarker.Length)..^".sql".Length],
                Script: ReadResource(assembly, name)))
            .ToList();
    }

    /// <summary>
    /// One statement per entry, comments removed. {{ASYNC}} becomes ASYNC on Aurora DSQL, which
    /// builds indexes in the background, and nothing on PostgreSQL.
    /// </summary>
    internal static IReadOnlyList<string> SplitStatements(string script, bool dsql)
    {
        var withoutComments = string.Join(
            '\n',
            script.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split('\n')
                .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));
        return withoutComments
            .Split(";\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(statement => statement.TrimEnd(';').Trim())
            .Where(statement => statement.Length > 0)
            .Select(statement => statement
                .Replace(" {{ASYNC}} ", dsql ? " ASYNC " : " ", StringComparison.Ordinal))
            .ToList();
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Migration script {name} is missing from the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task<HashSet<string>> ReadAppliedAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using var command = connection.CreateCommand();
        command.CommandText = """SELECT "Version" FROM schema_migrations""";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }

    /// <summary>
    /// Runs one statement. Aurora DSQL can refuse a statement that follows a schema change
    /// with a concurrency error (SQLSTATE 40001); it works when tried again.
    /// </summary>
    private async Task ExecuteAsync(DbConnection connection, string statement, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = statement;
                await command.ExecuteNonQueryAsync(cancellationToken);
                return;
            }
            catch (PostgresException exception) when (
                attempt < MaxAttempts && exception.SqlState is PostgresErrorCodes.SerializationFailure or "OC000" or "OC001")
            {
                LogRetry(logger, exception.SqlState, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
            }
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied PostgreSQL migration {Version}")]
    private static partial void LogApplied(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Schema statement refused with SQLSTATE {SqlState}, attempt {Attempt}; trying again")]
    private static partial void LogRetry(ILogger logger, string sqlState, int attempt);
}
