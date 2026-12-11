using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SettleDesk.Infrastructure.Persistence.Postgres;

/// <summary>
/// Does the work of foreign keys where the database has none. Aurora DSQL does not enforce
/// them, so the PostgreSQL migration set declares none, and this interceptor checks every
/// reference before a save: a row may only point at a row that exists. It reads the
/// relationships from the EF model, so a new relationship is covered without new code.
/// The failure is a <see cref="DbUpdateException"/>, the same type SQL Server's foreign keys cause.
/// </summary>
internal sealed class ReferenceGuardInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            foreach (var (entry, foreignKey, values) in ReferencesToCheck(context))
            {
                var principal = await context.FindAsync(foreignKey.PrincipalEntityType.ClrType, values, cancellationToken);
                ThrowIfMissing(principal, entry, foreignKey, values);
            }
        }

        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            foreach (var (entry, foreignKey, values) in ReferencesToCheck(context))
            {
                ThrowIfMissing(context.Find(foreignKey.PrincipalEntityType.ClrType, values), entry, foreignKey, values);
            }
        }

        return base.SavingChanges(eventData, result);
    }

    private static List<(EntityEntry Entry, IForeignKey ForeignKey, object[] Values)> ReferencesToCheck(DbContext context)
    {
        var references = new List<(EntityEntry, IForeignKey, object[])>();
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State == EntityState.Deleted)
            {
                if (entry.Metadata.GetReferencingForeignKeys().Any())
                {
                    // Nothing in SettleDesk deletes a row that others point at. Without foreign
                    // keys a delete could leave orphans, so it is refused instead of checked.
                    throw new DbUpdateException(
                        $"A {entry.Metadata.ClrType.Name} cannot be deleted: other rows may refer to it and this database has no foreign keys.");
                }

                continue;
            }

            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            foreach (var foreignKey in entry.Metadata.GetForeignKeys())
            {
                var changed = entry.State == EntityState.Added
                    || foreignKey.Properties.Any(property => entry.Property(property.Name).IsModified);
                var values = foreignKey.Properties.Select(property => entry.Property(property.Name).CurrentValue).ToArray();
                if (changed && values.All(value => value is not null))
                {
                    references.Add((entry, foreignKey, values.Select(value => value!).ToArray()));
                }
            }
        }

        return references;
    }

    private static void ThrowIfMissing(object? principal, EntityEntry entry, IForeignKey foreignKey, object[] values)
    {
        if (principal is null)
        {
            throw new DbUpdateException(
                $"{entry.Metadata.ClrType.Name}.{string.Join("+", foreignKey.Properties.Select(p => p.Name))} = {string.Join(", ", values)} " +
                $"refers to a {foreignKey.PrincipalEntityType.ClrType.Name} that does not exist.");
        }
    }
}
