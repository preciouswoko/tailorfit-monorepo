using Microsoft.Extensions.Configuration;
using TailorFit.BuildingBlocks.Infrastructure.Storage;
using Xunit;

namespace TailorFit.Tests.Unit;

public sealed class R2ObjectStorageTests
{
    [Fact]
    public void PresignedUrls_UseSigV4WithAutoRegion()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["R2_ACCOUNT_ID"] = "acct1234567890",
                ["R2_ACCESS_KEY_ID"] = "test-access-key",
                ["R2_SECRET_ACCESS_KEY"] = "test-secret-key",
                ["R2_BUCKET"] = "tailorfit-staging"
            })
            .Build();

        var storage = new R2ObjectStorage(config);

        var putUrl = storage.CreatePresignedPutUrl("custom-requests/REQ-1/photo.jpg", "image/jpeg");
        var getUrl = storage.CreatePresignedGetUrl("custom-requests/REQ-1/photo.jpg");

        foreach (var url in new[] { putUrl, getUrl })
        {
            Assert.Contains("X-Amz-Algorithm=AWS4-HMAC-SHA256", url, StringComparison.Ordinal);
            Assert.Contains("X-Amz-Credential=", url, StringComparison.Ordinal);
            Assert.Contains("%2Fauto%2Fs3%2Faws4_request", url, StringComparison.Ordinal);
            Assert.Contains("X-Amz-Signature=", url, StringComparison.Ordinal);
            Assert.DoesNotContain("AWSAccessKeyId=", url, StringComparison.Ordinal);
        }
    }
}
