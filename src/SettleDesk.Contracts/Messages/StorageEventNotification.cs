using System.Text.Json.Serialization;

namespace SettleDesk.Contracts.Messages;

/// <summary>
/// The part of an S3 event notification the pipeline reads. S3 sends this JSON to
/// ingest-queue for every object created under incoming/.
/// </summary>
public sealed record StorageEventNotification
{
    /// <summary>Set to "s3:TestEvent" on the message S3 sends when a notification is configured.</summary>
    [JsonPropertyName("Event")]
    public string? Event { get; init; }

    [JsonPropertyName("Records")]
    public IReadOnlyList<StorageEventRecord>? Records { get; init; }
}

public sealed record StorageEventRecord
{
    [JsonPropertyName("eventName")]
    public string? EventName { get; init; }

    [JsonPropertyName("s3")]
    public StorageEventEntity? S3 { get; init; }
}

public sealed record StorageEventEntity
{
    [JsonPropertyName("bucket")]
    public StorageEventBucket? Bucket { get; init; }

    [JsonPropertyName("object")]
    public StorageEventObject? Object { get; init; }
}

public sealed record StorageEventBucket
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }
}

public sealed record StorageEventObject
{
    /// <summary>URL-encoded object key.</summary>
    [JsonPropertyName("key")]
    public string? Key { get; init; }

    [JsonPropertyName("eTag")]
    public string? ETag { get; init; }

    [JsonPropertyName("versionId")]
    public string? VersionId { get; init; }
}
