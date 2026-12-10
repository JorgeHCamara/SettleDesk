namespace SettleDesk.Application.Processing;

/// <summary>
/// What a stage does when its time ran out. The worker cancels the stage two seconds before
/// the function would be killed; those two seconds are for writing the failed attempt.
/// </summary>
internal static class StageDeadline
{
    /// <summary>Time allowed for releasing the claim and writing the attempt after a cancellation.</summary>
    public static readonly TimeSpan RecordingBudget = TimeSpan.FromMilliseconds(1500);

    /// <summary>The caller's token, unless the failure is a cancellation: then a fresh one with <see cref="RecordingBudget"/>.</summary>
    public static CancellationTokenSource ForRecording(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException)
        {
            return new CancellationTokenSource(RecordingBudget);
        }

        return CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    }

    public static string Describe(Exception exception, int maxLength)
    {
        var text = exception is OperationCanceledException
            ? "Timeout: the stage did not finish before the function's deadline."
            : $"{exception.GetType().Name}: {exception.Message}";
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}
