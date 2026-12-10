using System.Collections.Concurrent;
using SettleDesk.Application.Observability;

namespace SettleDesk.Testing;

/// <summary>Remembers what was recorded and passes it on to the meter, so MeterListener tests still see it.</summary>
public sealed class RecordingMetrics : IMetrics
{
    private readonly MeterMetrics _meter = new();

    public ConcurrentQueue<(string Name, long Value, IReadOnlyDictionary<string, string> Tags)> Counts { get; } = new();

    public ConcurrentQueue<(string Name, double Seconds, IReadOnlyDictionary<string, string> Tags)> Durations { get; } = new();

    public int Flushes { get; private set; }

    public void Count(string name, IReadOnlyList<KeyValuePair<string, string>> tags, long value = 1)
    {
        Counts.Enqueue((name, value, tags.ToDictionary(t => t.Key, t => t.Value)));
        _meter.Count(name, tags, value);
    }

    public void RecordSeconds(string name, double seconds, IReadOnlyList<KeyValuePair<string, string>> tags)
    {
        Durations.Enqueue((name, seconds, tags.ToDictionary(t => t.Key, t => t.Value)));
        _meter.RecordSeconds(name, seconds, tags);
    }

    public void Flush() => Flushes++;

    public long Total(string name, string stage) =>
        Counts.Where(c => c.Name == name && c.Tags.GetValueOrDefault("stage") == stage).Sum(c => c.Value);

    public IReadOnlyList<string> Outcomes(string stage) =>
        [.. Durations.Where(d => d.Tags.GetValueOrDefault("stage") == stage).Select(d => d.Tags["outcome"])];
}
