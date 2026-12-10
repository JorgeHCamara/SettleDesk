using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace SettleDesk.Application.Observability;

/// <summary>
/// <see cref="IMetrics"/> on System.Diagnostics.Metrics. Whoever listens to the meter decides
/// where the numbers go: the OpenTelemetry SDK in a host that exports, a MeterListener in tests,
/// nobody at all otherwise.
/// </summary>
public sealed class MeterMetrics(Action? flush = null) : IMetrics
{
    public const string MeterName = "SettleDesk.Pipeline";

    /// <summary>Stage durations run from milliseconds (a duplicate) to a Lambda timeout.</summary>
    private static readonly double[] SecondsBuckets = [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60];

    // Instruments belong to the process, not to one instance: creating one twice would report it twice.
    private static readonly Meter Meter = new(MeterName);
    private static readonly ConcurrentDictionary<string, Counter<long>> Counters = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Histogram<double>> Histograms = new(StringComparer.Ordinal);

    public void Count(string name, IReadOnlyList<KeyValuePair<string, string>> tags, long value = 1)
    {
        ArgumentNullException.ThrowIfNull(tags);
        Counters
            .GetOrAdd(name, static n => Meter.CreateCounter<long>(n, description: PipelineMetricNames.Describe(n)))
            .Add(value, ToTagList(tags));
    }

    public void RecordSeconds(string name, double seconds, IReadOnlyList<KeyValuePair<string, string>> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        Histograms
            .GetOrAdd(name, static n => Meter.CreateHistogram(
                n,
                unit: "s",
                description: PipelineMetricNames.Describe(n),
                advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = SecondsBuckets }))
            .Record(seconds, ToTagList(tags));
    }

    public void Flush() => flush?.Invoke();

    private static System.Diagnostics.TagList ToTagList(IReadOnlyList<KeyValuePair<string, string>> tags)
    {
        var list = default(System.Diagnostics.TagList);
        foreach (var tag in tags)
        {
            list.Add(tag.Key, tag.Value);
        }

        return list;
    }
}
