using System.Text;
using System.Text.Json;
using SettleDesk.Application.Observability;

namespace SettleDesk.Infrastructure.Telemetry;

/// <summary>
/// <see cref="IMetrics"/> as CloudWatch Embedded Metric Format: one JSON line per measurement
/// on standard output. CloudWatch Logs turns the lines of a Lambda function into metrics, so
/// nothing has to be sent and nothing has to be flushed.
/// </summary>
public sealed class EmfMetrics(string serviceName, TextWriter output, TimeProvider timeProvider) : IMetrics
{
    public const string Namespace = "SettleDesk";

    private readonly Lock _gate = new();

    public void Count(string name, IReadOnlyList<KeyValuePair<string, string>> tags, long value = 1) =>
        Write(name, "Count", writer => writer.WriteNumber(name, value), tags);

    public void RecordSeconds(string name, double seconds, IReadOnlyList<KeyValuePair<string, string>> tags) =>
        Write(name, "Seconds", writer => writer.WriteNumber(name, seconds), tags);

    public void Flush()
    {
        lock (_gate)
        {
            output.Flush();
        }
    }

    private void Write(string name, string unit, Action<Utf8JsonWriter> writeValue, IReadOnlyList<KeyValuePair<string, string>> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("_aws");
            writer.WriteNumber("Timestamp", timeProvider.GetUtcNow().ToUnixTimeMilliseconds());
            writer.WriteStartArray("CloudWatchMetrics");
            writer.WriteStartObject();
            writer.WriteString("Namespace", Namespace);
            writer.WriteStartArray("Dimensions");
            writer.WriteStartArray();
            writer.WriteStringValue("service");
            foreach (var tag in tags)
            {
                writer.WriteStringValue(tag.Key);
            }

            writer.WriteEndArray();
            writer.WriteEndArray();
            writer.WriteStartArray("Metrics");
            writer.WriteStartObject();
            writer.WriteString("Name", name);
            writer.WriteString("Unit", unit);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteString("service", serviceName);
            foreach (var tag in tags)
            {
                writer.WriteString(tag.Key, tag.Value);
            }

            writeValue(writer);
            writer.WriteEndObject();
        }

        var line = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        lock (_gate)
        {
            output.WriteLine(line);
        }
    }
}
