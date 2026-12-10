namespace SettleDesk.Application.Observability;

/// <summary>
/// Where the pipeline writes its numbers. Workers are Lambda functions and cannot be scraped,
/// so they push: OpenTelemetry (OTLP) to Prometheus locally, CloudWatch Embedded Metric Format
/// lines in AWS. The code that counts does not know which.
/// </summary>
public interface IMetrics
{
    /// <summary>Adds to a counter.</summary>
    void Count(string name, IReadOnlyList<KeyValuePair<string, string>> tags, long value = 1);

    /// <summary>Records one duration, in seconds, in a histogram.</summary>
    void RecordSeconds(string name, double seconds, IReadOnlyList<KeyValuePair<string, string>> tags);

    /// <summary>
    /// Sends what has been recorded so far. A Lambda function calls this at the end of every
    /// invocation, because the process is frozen until the next one.
    /// </summary>
    void Flush();
}
