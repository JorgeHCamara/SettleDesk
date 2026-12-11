namespace SettleDesk.Contracts.Reconciliation;

/// <summary>One thing a reconciliation run found that still needs a person.</summary>
public sealed record LeftoverDto(string Kind, string EntityType, Guid EntityId, string Reference, string Detail);

/// <summary>A reconciliation report without its list of leftovers.</summary>
public record ReconciliationReportSummaryDto
{
    public required Guid Id { get; init; }

    public required string RunId { get; init; }

    /// <summary>Running, Completed or Failed.</summary>
    public required string Status { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }

    public required int InvoicesChecked { get; init; }

    public required int DeliveriesChecked { get; init; }

    public required int SettlementLinesChecked { get; init; }

    public required int DocumentsChecked { get; init; }

    public required int LeftoverCount { get; init; }

    public string? FailureReason { get; init; }
}

public sealed record ReconciliationReportDto : ReconciliationReportSummaryDto
{
    public required IReadOnlyList<LeftoverDto> Leftovers { get; init; }
}

/// <summary>
/// The answer to "run the reconciliation now". AlreadyRun: this key started a run before,
/// nothing new was started.
/// </summary>
public sealed record ReconciliationRunResultDto(string RunId, string? ExecutionArn, bool AlreadyRun);

/// <summary>
/// What the state machine sends to the reconcile function. Action is reconcile, report or
/// fail; RunId is the execution name.
/// </summary>
public sealed record ReconcileRequest
{
    public string? Action { get; init; }

    public string? RunId { get; init; }

    public string? Error { get; init; }

    public string? Cause { get; init; }
}

/// <summary>What the reconcile function answers. Small on purpose: the state carries no findings.</summary>
public sealed record ReconcileResponse(string RunId, Guid ReportId, string Status, int LeftoverCount);
