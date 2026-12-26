using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace SolarRoofAI.Api.Services.Storage;

public sealed class R2ImageryStore(
    IAmazonS3 s3,
    IOptions<R2Options> options,
    ILogger<R2ImageryStore> logger) : IImageryStore
{
    private readonly R2Options _opt = options.Value;

    public async Task<string> PutAsync(Guid analysisId, byte[] bytes, string contentType, CancellationToken ct, Guid? attemptId = null)
    {
        var key = ImageryKeys.For(analysisId, contentType, attemptId);

        using var ms = new MemoryStream(bytes, writable: false);

        var request = new PutObjectRequest
        {
            BucketName = _opt.BucketName,
            Key = key,
            InputStream = ms,
            ContentType = contentType,

            // R2 nuk e implementon CRC32 checksum-in qe AWS SDK v4 e dergon by default.
            // Pa kete: "Header 'x-amz-checksum-algorithm' with value 'CRC32' not implemented".
            DisableDefaultChecksumValidation = true,

            // R2 s'e implementon as chunked payload signing te SDK v4.
            // Pa kete: "STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented".
            DisablePayloadSigning = true
        };

        await s3.PutObjectAsync(request, ct);

        logger.LogInformation("Imagery u ngarkua ne R2: {Key} ({ByteCount} bytes)", key, bytes.Length);
        return key;
    }

    public async Task<StoredImagery?> GetAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            var response = await s3.GetObjectAsync(_opt.BucketName, objectKey, ct);

            return new StoredImagery(
                response.ResponseStream,
                response.Headers.ContentType ?? "application/octet-stream",
                response.ContentLength);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            logger.LogWarning("Imagery object {Key} nuk u gjet ne R2.", objectKey);
            return null;
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            await s3.DeleteObjectAsync(_opt.BucketName, objectKey, ct);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // veq injoroje, objekti s'ekziston
        }
    }
}
