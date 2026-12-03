using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace TailorFit.Api.Services;

public interface IR2StorageService
{
    bool IsConfigured { get; }
    string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15);
    string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15);
}

public class R2StorageService : IR2StorageService
{
    private readonly IAmazonS3? _s3;
    private readonly string _bucket;

    public bool IsConfigured => _s3 is not null && !string.IsNullOrWhiteSpace(_bucket);

    public R2StorageService(IConfiguration config)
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
                ForcePathStyle = true
            };
            _s3 = new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), s3Config);
        }
    }

    public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15)
    {
        if (!IsConfigured) throw new InvalidOperationException("Cloudflare R2 credentials are not configured.");
        var req = new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.PUT,
            ContentType = contentType,
            Expires = DateTime.UtcNow.AddMinutes(expiresMinutes)
        };
        return _s3!.GetPreSignedURL(req);
    }

    public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15)
    {
        if (!IsConfigured) throw new InvalidOperationException("Cloudflare R2 credentials are not configured.");
        var req = new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = objectKey,
            Verb = HttpVerb.GET,
            Expires = DateTime.UtcNow.AddMinutes(expiresMinutes)
        };
        return _s3!.GetPreSignedURL(req);
    }
}
