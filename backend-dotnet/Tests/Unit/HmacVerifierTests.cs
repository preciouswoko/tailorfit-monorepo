using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Measurement.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests;

public class HmacVerifierTests
{
    [Fact]
    public void Verify_ValidTimestampAndSignature_ReturnsTrue()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var ts = now.ToUnixTimeSeconds().ToString();
        var body = "{\"scanId\":\"SCN-1\",\"status\":\"Completed\"}";
        var secret = "super-secret-hmac-key";
        var sig = HmacVerifier.ComputeSignature(ts, body, secret);

        Assert.True(HmacVerifier.Verify(ts, sig, body, secret, now));
    }

    [Fact]
    public void Verify_MissingSecret_FailsClosed()
    {
        Assert.False(HmacVerifier.Verify("1700000000", "abc", "{}", ""));
    }

    [Fact]
    public void Verify_ExpiredTimestamp_ReturnsFalse()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_600);
        var oldTs = "1700000000";
        var body = "{}";
        var secret = "super-secret-hmac-key";
        var sig = HmacVerifier.ComputeSignature(oldTs, body, secret);

        Assert.False(HmacVerifier.Verify(oldTs, sig, body, secret, now));
    }
}
