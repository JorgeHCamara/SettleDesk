namespace SettleDesk.Domain.Settlement;

public enum InvoiceStatus
{
    /// <summary>Recorded, not yet compared with a contract.</summary>
    Draft = 0,

    /// <summary>Amount and quantity agree with the contract and the delivery, within tolerance.</summary>
    Matched = 1,

    /// <summary>At least one discrepancy is open. An analyst has to look at it.</summary>
    Held = 2,

    /// <summary>Released for settlement by an analyst. Final.</summary>
    Released = 3,
}

public enum DiscrepancyType
{
    QuantityMismatch = 0,
    AmountMismatch = 1,
    MissingContract = 2,

    /// <summary>The delivery was graded below the contract grade or carried more dockage than the contract allows.</summary>
    QualityAdjustment = 3,
}

public enum DiscrepancyStatus
{
    Open = 0,
    Resolved = 1,
}
