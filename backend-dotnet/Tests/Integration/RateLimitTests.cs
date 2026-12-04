using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Sign-in is throttled per client address so password guessing cannot run unbounded.</summary>
[Collection(IntegrationCollection.Name)]
public class RateLimitTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Login_returns_429_after_the_per_minute_limit()
    {
        using var limited = api.WithWebHostBuilder(builder =>
            builder.UseSetting("AUTH_RATE_LIMIT_PER_MINUTE", "2"));

        var client = limited.CreateClient();
        var request = new LoginRequest("nobody@integration.test", "wrong-password");

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var response = await client.PostAsJsonAsync("/api/auth/login", request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var throttled = await client.PostAsJsonAsync("/api/auth/login", request);

        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
    }
}
