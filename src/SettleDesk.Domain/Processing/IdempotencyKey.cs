using System.Security.Cryptography;
using System.Text;
using SettleDesk.Domain.Common;

namespace SettleDesk.Domain.Processing;

/// <summary>
/// Identifies one unit of work: one version of one stored object at one pipeline stage.
/// SHA-256 over bucket, key, version id (or ETag) and stage, as lowercase hex.
/// </summary>
public static class IdempotencyKey
{
    public static string Compute(string bucket, string objectKey, string versionOrETag, ProcessingStage stage)
    {
        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(objectKey) || string.IsNullOrWhiteSpace(versionOrETag))
        {
            throw new DomainException("Bucket, object key and version or ETag are required for an idempotency key.");
        }

        // The separator cannot appear in a bucket name, so two different inputs never join to the same text.
        var material = string.Join('\n', bucket, objectKey, versionOrETag.Trim('"'), stage.ToString());
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}
