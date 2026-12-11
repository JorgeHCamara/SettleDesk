using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Reconciliation;

public enum ReconciliationStatus
{
    /// <summary>The run started. Its findings may or may not be recorded yet.</summary>
    Running,

    /// <summary>The run compared everything and the report is final.</summary>
    Completed,

    /// <summary>The run stopped with an error. The reason is on the report.</summary>
    Failed,
}

/// <summary>
/// The result of one reconciliation run. The run id is the name of the state machine
/// execution, so a step that is retried finds its own report again and does not write a second one.
/// </summary>
public sealed class ReconciliationReport
{
    public const int RunIdMaxLength = 80;
    public const int FailureReasonMaxLength = 1000;

    private ReconciliationReport()
    {
        RunId = null!;
        Leftovers = [];
    }

    public ReconciliationReport(Guid id, string runId, DateTimeOffset startedAt)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        RunId = Guard.NotBlank(runId, nameof(RunId), RunIdMaxLength);
        StartedAt = startedAt;
        Status = ReconciliationStatus.Running;
        Leftovers = [];
    }

    public Guid Id { get; private set; }

    public string RunId { get; private set; }

    public ReconciliationStatus Status { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    /// <summary>When the comparison finished and the findings were saved. Null until then.</summary>
    public DateTimeOffset? ComparedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public int InvoicesChecked { get; private set; }

    public int DeliveriesChecked { get; private set; }

    public int SettlementLinesChecked { get; private set; }

    public int DocumentsChecked { get; private set; }

    public int LeftoverCount { get; private set; }

    public IReadOnlyList<Leftover> Leftovers { get; private set; }

    public string? FailureReason { get; private set; }

    public void RecordFindings(ReconciliationSnapshot snapshot, IReadOnlyList<Leftover> leftovers, DateTimeOffset comparedAt)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(leftovers);
        if (Status == ReconciliationStatus.Completed)
        {
            throw new DomainException("A completed reconciliation report does not change.");
        }

        InvoicesChecked = snapshot.Invoices.Count;
        DeliveriesChecked = snapshot.Deliveries.Count;
        SettlementLinesChecked = snapshot.SettlementLines.Count;
        DocumentsChecked = snapshot.Documents.Count;
        Leftovers = [.. leftovers];
        LeftoverCount = leftovers.Count;
        ComparedAt = comparedAt;
        Status = ReconciliationStatus.Running;
        FailureReason = null;
    }

    /// <summary>Makes the report final. Asking twice changes nothing.</summary>
    public void Complete(DateTimeOffset completedAt)
    {
        if (Status == ReconciliationStatus.Completed)
        {
            return;
        }

        if (ComparedAt is null)
        {
            throw new DomainException("A reconciliation report is completed only after its findings are recorded.");
        }

        Status = ReconciliationStatus.Completed;
        CompletedAt = completedAt;
        FailureReason = null;
    }

    /// <summary>Records why the run stopped. A completed report stays completed.</summary>
    public void Fail(string reason, DateTimeOffset failedAt)
    {
        if (Status == ReconciliationStatus.Completed)
        {
            return;
        }

        var text = string.IsNullOrWhiteSpace(reason) ? "The run failed without a reason." : reason.Trim();
        FailureReason = text.Length > FailureReasonMaxLength ? text[..FailureReasonMaxLength] : text;
        Status = ReconciliationStatus.Failed;
        CompletedAt = failedAt;
    }
}
