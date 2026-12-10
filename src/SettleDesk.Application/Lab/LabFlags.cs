namespace SettleDesk.Application.Lab;

/// <summary>
/// The practice failures that are switched on right now. All off is the normal state.
/// The failure injector writes them; the API and the workers read them.
/// </summary>
public sealed record LabFlags
{
    public static readonly LabFlags Off = new();

    /// <summary>The extract stage waits this long before it reads the document. Above the function timeout it never finishes.</summary>
    public int ExtractDelaySeconds { get; init; }

    /// <summary>Every settlement read waits this long inside SQL Server.</summary>
    public int SlowSqlMilliseconds { get; init; }

    /// <summary>The API throws on every business route, as a bad release would.</summary>
    public bool ApiFault { get; init; }

    public bool AnyOn => ExtractDelaySeconds > 0 || SlowSqlMilliseconds > 0 || ApiFault;
}

/// <summary>Where the flags are kept (one DynamoDB item), shared by every process of the stack.</summary>
public interface ILabFlagStore
{
    Task<LabFlags> GetAsync(CancellationToken cancellationToken);

    Task SetAsync(LabFlags flags, CancellationToken cancellationToken);
}

/// <summary>What the pipeline and the API ask before they do work. Never throws: a lab that cannot be read is a lab that is off.</summary>
public interface ILabFlags
{
    ValueTask<LabFlags> CurrentAsync(CancellationToken cancellationToken);
}

/// <summary>The lab is not part of this process (Lab:Enabled is false, as in AWS). Nothing is read anywhere.</summary>
public sealed class NoLabFlags : ILabFlags
{
    public ValueTask<LabFlags> CurrentAsync(CancellationToken cancellationToken) => ValueTask.FromResult(LabFlags.Off);
}

/// <summary>Reads the store at most once per <see cref="MaxAge"/>, so a request costs no extra round trip.</summary>
public sealed class CachedLabFlags(ILabFlagStore store, TimeProvider timeProvider) : ILabFlags
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(2);

    private readonly Lock _gate = new();
    private LabFlags _flags = LabFlags.Off;
    private DateTimeOffset _readAt;
    private bool _hasRead;

    public async ValueTask<LabFlags> CurrentAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_hasRead && timeProvider.GetUtcNow() - _readAt < MaxAge)
            {
                return _flags;
            }
        }

        LabFlags flags;
#pragma warning disable CA1031 // The lab must never be the reason real work fails.
        try
        {
            flags = await store.GetAsync(cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            flags = LabFlags.Off;
        }
#pragma warning restore CA1031

        lock (_gate)
        {
            _flags = flags;
            _readAt = timeProvider.GetUtcNow();
            _hasRead = true;
        }

        return flags;
    }
}
