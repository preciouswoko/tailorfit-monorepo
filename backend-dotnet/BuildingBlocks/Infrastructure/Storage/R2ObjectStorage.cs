using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Storage;

/// <summary>Cloudflare R2 (S3-compatible) implementation of <see cref="IObjectStorage"/>.</summary>
public sealed class R2ObjectStorage : IObjectStorage
{
    static R2ObjectStorage()
    {
        // Cloudflare R2 rejects SigV2 with HTTP 401; always sign pre-signed URLs with SigV4.
        AWSConfigsS3.UseSignatureVersion4 = true;
    }

    private readonly IAmazonS3? _s3;
    private readonly string _bucket;

    public R2ObjectStorage(IConfiguration config)
    {
        var accountId = config["R2_ACCOUNT_ID"];
        var accessKey = config["R2_ACCESS_KEY_ID"];
        var secretKey = config["R2_SECRET_ACCESS_KEY"];
        _bucket = config["R2_BUCKET"] ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(accountId) &&
            !string.IsNullOrWhiteSpace(accessKey) &&
            !string.IsNullOrWhiteSpace(secretKey) &&
            !string.IsNullOrWhiteSpace(_bucket))
        {
            var s3Config = new AmazonS3Config
            {
                ServiceURL = $"https://{accountId}.r2.cloudflarestorage.com",
                AuthenticationRegion = "auto",
                ForcePathStyle = true
            };
            _s3 = new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), s3Config);
        }
    }

    public bool IsConfigured => _s3 is not null && !string.IsNullOrWhiteSpace(_bucket);

    public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) =>
        Presign(new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = DateTime.UtcNow.AddMinutes(expiresMinutes)
        });

    public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) =>
        Presign(new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.AddMinutes(expiresMinutes)
        });

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Cloudflare R2 credentials are not configured.");

        try
        {
            await _s3!.GetObjectMetadataAsync(_bucket, objectKey, ct);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
    {
        if (objectKeys.Count == 0) return 0;
        if (!IsConfigured) throw new InvalidOperationException("Cloudflare R2 credentials are not configured.");

        var sent = 0;
        foreach (var batch in objectKeys.Chunk(1000))
        {
            var request = new DeleteObjectsRequest
            {
                BucketName = _bucket,
                Objects = batch.Select(key => new KeyVersion { Key = key }).ToList()
            };

            await _s3!.DeleteObjectsAsync(request, ct);
            sent += batch.Length;
        }

        return sent;
    }

    private string Presign(GetPreSignedUrlRequest request)
    {
        if (!IsConfigured) throw new InvalidOperationException("Cloudflare R2 credentials are not configured.");
        return _s3!.GetPreSignedURL(request);
    }
}
