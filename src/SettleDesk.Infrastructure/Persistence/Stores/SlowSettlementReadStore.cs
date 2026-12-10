using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Lab;
using SettleDesk.Application.Settlement;
using SettleDesk.Contracts.Settlement;

namespace SettleDesk.Infrastructure.Persistence.Stores;

/// <summary>
/// Practice failure "slow SQL". Wraps the settlement read store and, while the flag is on,
/// makes SQL Server wait before every read, so the time shows up where a slow query would:
/// in the database timings and in the duration of the API routes that read invoices.
/// Registered only when Lab:Enabled is true.
/// </summary>
internal sealed class SlowSettlementReadStore(SettlementReadStore inner, SettleDeskDbContext db, ILabFlags lab) : ISettlementReadStore
{
    public const int MaxDelayMilliseconds = 30_000;

    public async Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken);
        return await inner.ListInvoicesAsync(cancellationToken);
    }

    public async Task<InvoiceDto?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken);
        return await inner.FindInvoiceAsync(invoiceId, cancellationToken);
    }

    public async Task<SettlementQueueDto> GetQueueAsync(CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken);
        return await inner.GetQueueAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEntryDto>> ListAuditAsync(Guid? entityId, int take, CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken);
        return await inner.ListAuditAsync(entityId, take, cancellationToken);
    }

    private async Task DelayAsync(CancellationToken cancellationToken)
    {
        var milliseconds = Math.Min((await lab.CurrentAsync(cancellationToken)).SlowSqlMilliseconds, MaxDelayMilliseconds);
        if (milliseconds <= 0 || !db.Database.IsSqlServer())
        {
            return;
        }

        // WAITFOR takes a literal, not a parameter. The text is built from a clamped integer only.
        var time = TimeSpan.FromMilliseconds(milliseconds).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
#pragma warning disable EF1002 // No user input reaches this statement.
        await db.Database.ExecuteSqlRawAsync($"WAITFOR DELAY '{time}'", cancellationToken);
#pragma warning restore EF1002
    }
}
