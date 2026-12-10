namespace SettleDesk.Domain.Processing;

/// <summary>The pipeline step an attempt belongs to.</summary>
public enum ProcessingStage
{
    Upload = 0,
    Extract = 1,
    Match = 2,
}

public enum AttemptOutcome
{
    Succeeded = 0,
    Failed = 1,
}
