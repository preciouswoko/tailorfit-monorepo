using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Sign-in, sign-up and password reset are throttled per client address so guessing cannot run unbounded; calls that
/// reach Paystack are throttled per user (T41).
/// </summary>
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

    [Fact]
    public async Task Password_reset_returns_429_after_the_per_minute_limit()
    {
        using var limited = api.WithWebHostBuilder(builder =>
            builder.UseSetting("AUTH_RATE_LIMIT_PER_MINUTE", "2"));

        var client = limited.CreateClient();
        var request = new PasswordResetRequest("nobody@integration.test");

        for (var attempt = 1; attempt <= 2; attempt++)
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/password-reset/request", request)).StatusCode);

        var throttled = await client.PostAsJsonAsync("/api/auth/password-reset/request", request);

        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.NotNull(throttled.Headers.RetryAfter);
    }

    [Fact]
    public async Task Payment_calls_are_limited_per_user_not_per_address()
    {
        var first = await api.CreateClientAsync(TestRoles.Customer);
        var second = await api.CreateClientAsync(TestRoles.Customer);
        using var limited = api.WithWebHostBuilder(builder =>
            builder.UseSetting("PAYMENT_RATE_LIMIT_PER_MINUTE", "2"));

        var firstClient = SignedIn(limited, first);
        for (var attempt = 1; attempt <= 2; attempt++)
            Assert.Equal(HttpStatusCode.NotFound, (await firstClient.GetAsync("/api/payments/PAY-UNKNOWN")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await firstClient.GetAsync("/api/payments/PAY-UNKNOWN")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SignedIn(limited, second).GetAsync("/api/payments/PAY-UNKNOWN")).StatusCode);
    }

    private static HttpClient SignedIn(WebApplicationFactory<Program> factory, TestUserClient user)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = user.Http.DefaultRequestHeaders.Authorization;
        return client;
    }
}
