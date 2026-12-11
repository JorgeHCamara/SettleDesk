using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using SettleDesk.Application.Processing;
using SettleDesk.Application.Settlement;
using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Processing;
using SettleDesk.Domain.Settlement;

namespace SettleDesk.Testing;

/// <summary>Idempotency records in memory, with the same three answers as the DynamoDB store.</summary>
public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly ConcurrentDictionary<string, bool> _completed = new();

    public IReadOnlyCollection<string> CompletedKeys => [.. _completed.Where(pair => pair.Value).Select(pair => pair.Key)];

    public IReadOnlyCollection<string> HeldKeys => [.. _completed.Where(pair => !pair.Value).Select(pair => pair.Key)];

    public Task<IdempotencyClaim> TryBeginAsync(string key, ProcessingStage stage, Guid documentId, CancellationToken cancellationToken)
    {
        if (_completed.TryAdd(key, false))
        {
            return Task.FromResult(IdempotencyClaim.Acquired);
        }

        return Task.FromResult(_completed[key] ? IdempotencyClaim.AlreadyCompleted : IdempotencyClaim.InProgress);
    }

    public Task CompleteAsync(string key, CancellationToken cancellationToken)
    {
        _completed[key] = true;
        return Task.CompletedTask;
    }

    public Task ReleaseAsync(string key, CancellationToken cancellationToken)
    {
        _completed.TryRemove(new KeyValuePair<string, bool>(key, false));
        return Task.CompletedTask;
    }

    /// <summary>Simulates another delivery that holds the claim right now.</summary>
    public void Hold(string key) => _completed[key] = false;

    /// <summary>Simulates a record removed by its TTL.</summary>
    public void Expire(string key) => _completed.TryRemove(key, out _);
}

/// <summary>The relational settlement store in memory, with the unique rule on reference and issuer.</summary>
public sealed class InMemorySettlementRepository : ISettlementRepository
{
    public List<ContractCandidate> Contracts { get; } = [];

    public List<Delivery> Deliveries { get; } = [];

    public List<Invoice> Invoices { get; } = [];

    public List<AuditEntry> Audit { get; } = [];

    public List<SettlementLine> Lines { get; } = [];

    public int SaveCount { get; private set; }

    public bool FailWrites { get; set; }

    public Task<IReadOnlyList<ContractCandidate>> ListContractCandidatesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ContractCandidate>>([.. Contracts]);

    public Task<Contract?> FindContractAsync(Guid contractId, CancellationToken cancellationToken) =>
        Task.FromResult(Contracts.Select(c => c.Contract).SingleOrDefault(c => c.Id == contractId));

    public Task<IReadOnlyList<Delivery>> ListDeliveriesAsync(Guid contractId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Delivery>>([.. Deliveries.Where(d => d.ContractId == contractId)]);

    public Task<Delivery?> FindDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken) =>
        Task.FromResult(Deliveries.SingleOrDefault(d => d.Id == deliveryId));

    public Task<Invoice?> FindInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult(Invoices.SingleOrDefault(i => i.Id == invoiceId));

    public Task<Invoice?> FindInvoiceByDiscrepancyAsync(Guid discrepancyId, CancellationToken cancellationToken) =>
        Task.FromResult(Invoices.SingleOrDefault(i => i.Discrepancies.Any(d => d.Id == discrepancyId)));

    public Task<IReadOnlyList<Invoice>> ListUnreleasedInvoicesForDeliveryAsync(Guid deliveryId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Invoice>>([.. Invoices.Where(i => i.DeliveryId == deliveryId && i.Status != InvoiceStatus.Released)]);

    public Task<bool> TryAddInvoiceAsync(Invoice invoice, IReadOnlyCollection<AuditEntry> auditEntries, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        if (Invoices.Exists(i => i.Reference == invoice.Reference && i.IssuerKey == invoice.IssuerKey))
        {
            return Task.FromResult(false);
        }

        Invoices.Add(invoice);
        Audit.AddRange(auditEntries);
        return Task.FromResult(true);
    }

    public void Add(AuditEntry entry) => Audit.Add(entry);

    public void Add(SettlementLine line) => Lines.Add(line);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        SaveCount++;
        return Task.CompletedTask;
    }

    private void ThrowIfFailing()
    {
        if (FailWrites)
        {
            throw new InvalidOperationException("The database is unavailable (test).");
        }
    }
}

/// <summary>Counts settledesk_idempotency_rejections_total per stage while it is alive.</summary>
public sealed class RejectionCounter : IDisposable
{
    // The meter is process wide and test collections run in parallel. A measurement is
    // reported on the thread that records it, so the async flow tells whose it is: one made
    // under another counter's flow belongs to that counter.
    private static readonly AsyncLocal<RejectionCounter?> Owner = new();

    private readonly MeterListener _listener = new();
    private readonly ConcurrentDictionary<string, long> _counts = new();

    public RejectionCounter()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == PipelineMetrics.MeterName && instrument.Name == PipelineMetrics.IdempotencyRejectionsName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, measurement, tags, _) =>
        {
            if (Owner.Value is { } owner && !ReferenceEquals(owner, this))
            {
                return;
            }

            foreach (var tag in tags)
            {
                if (tag.Key == "stage" && tag.Value is string stage)
                {
                    _counts.AddOrUpdate(stage, measurement, (_, current) => current + measurement);
                }
            }
        });
        _listener.Start();
        Owner.Value = this;
    }

    public long Count(ProcessingStage stage) => _counts.GetValueOrDefault(stage.ToString());

    public void Dispose() => _listener.Dispose();
}
