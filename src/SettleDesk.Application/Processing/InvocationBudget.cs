namespace SettleDesk.Application.Processing;

/// <summary>
/// How a worker spends the time of one invocation on a batch of messages. A message is only
/// started while enough time is left to do it and to write a failed attempt if it is cut off.
/// Without this, one slow message used up the invocation, the function was killed while the
/// next message was in flight, and that message lost a delivery with nothing in the ledger
/// (INC-017).
/// </summary>
public static class InvocationBudget
{
    /// <summary>Kept back at the end of the invocation for writing a failed attempt and answering SQS.</summary>
    public static readonly TimeSpan Reserve = TimeSpan.FromSeconds(2);

    /// <summary>The least working time worth starting a message with.</summary>
    public static readonly TimeSpan MinimumWork = TimeSpan.FromSeconds(1);

    /// <summary>True when a message may be started with this much of the invocation left.</summary>
    public static bool CanStart(TimeSpan remaining) => remaining >= Reserve + MinimumWork;

    /// <summary>How long a message started now may work before it is cancelled.</summary>
    public static TimeSpan WorkTime(TimeSpan remaining) => remaining - Reserve;
}
