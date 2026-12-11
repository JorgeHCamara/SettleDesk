using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SettleDesk.Infrastructure.Persistence;

/// <summary>Reads provider errors the same way for SQL Server and PostgreSQL.</summary>
internal static class DbErrors
{
    /// <summary>
    /// SQL Server: 2601 is a duplicate key in a unique index, 2627 a unique constraint.
    /// PostgreSQL and Aurora DSQL: SQLSTATE 23505.
    /// </summary>
    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 }
            or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
