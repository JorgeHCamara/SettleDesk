using Amazon.S3;
using Amazon.S3.Model;
using SettleDesk.Application.Documents;

namespace SettleDesk.Infrastructure.Aws;

internal sealed class S3DocumentStore(IAmazonS3 s3, AwsOptions options) : IDocumentStore
{
    public string Bucket => options.DocumentsBucket;

    public async Task<StoredDocument> SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var response = await s3.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = Bucket,
                Key = storageKey,
                InputStream = content,
                ContentType = contentType,
                AutoCloseStream = false,
            },
            cancellationToken);

        return new StoredDocument(Bucket, storageKey, response.ETag.Trim('"'));
    }

    public async Task<DocumentContent> ReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        using var response = await s3.GetObjectAsync(
            new GetObjectRequest { BucketName = Bucket, Key = storageKey }, cancellationToken);
        using var buffer = new MemoryStream();
        await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
        return new DocumentContent(Bucket, storageKey, response.ETag.Trim('"'), buffer.ToArray());
    }
}
