namespace SettleDesk.Domain.Processing;

/// <summary>The pipeline step an attempt belongs to.</summary>
public enum ProcessingStage
{
    Upload = 0,
    Extract = 1,
    Match = 2,

    /// <summary>An operator moved the document's message from a dead-letter queue back to its queue.</summary>
    Redrive = 3,

    /// <summary>An operator sent one document through its stage again.</summary>
    Rerun = 4,

    /// <summary>An operator set the document aside for good.</summary>
    Quarantine = 5,
}

public enum AttemptOutcome
{
    Succeeded = 0,
    Failed = 1,
}
