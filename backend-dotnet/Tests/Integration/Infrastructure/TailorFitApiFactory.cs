using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Riders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Hosts the real API (all modules, real JWT auth, real EF Core migrations) against a real PostgreSQL 17 container.
/// External services stay unconfigured except object storage (<see cref="InMemoryObjectStorage"/>) and Paystack (<see cref="FakePaystack"/>).
/// </summary>
public sealed class TailorFitApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:17-alpine").Build();

    public const string AdminEmail = "admin@integration.test";
    public const string WebhookSecret = "integration-webhook-secret";
    private static readonly string Password = $"It-{Guid.NewGuid():N}";

    /// <summary>The password of every user <see cref="CreateClientAsync"/> registers.</summary>
    public static string UserPassword => Password;
    private static readonly string JwtSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public const string ResetLinkBase = "https://app.integration.test/reset-password";

    public const string WishlistLinkBase = "https://app.integration.test/w";

    /// <summary>Stands in for a trusted edge header such as CF-IPCountry.</summary>
    public const string CountryHeader = "X-Test-Country";

    public InMemoryObjectStorage Storage { get; } = new();
    public CapturingEmail Emails { get; } = new();
    public FakePaystack Paystack { get; } = new();
    public FakeGoogleRoutes Routes { get; } = new();
    public InMemoryRiderLocations RiderLocations { get; } = new();
    public CapturingLiveUpdates LiveUpdates { get; } = new();
    public FakeDesignIdeaWorker DesignIdeaWorker { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
        builder.UseSetting("JWT_SECRET", JwtSecret);
        builder.UseSetting("AUTH_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("SESSION_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("CLIENT_ERROR_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("PAYMENT_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("PAYMENT_STATUS_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("VOUCHER_RATE_LIMIT_PER_MINUTE", "100000");
        builder.UseSetting("BOOTSTRAP_ADMIN_EMAIL", AdminEmail);
        builder.UseSetting("BOOTSTRAP_ADMIN_PASSWORD", Password);
        builder.UseSetting("MODAL_WEBHOOK_HMAC_SECRET", WebhookSecret);
        builder.UseSetting("SEED_DEV_DATA", "false");
        builder.UseSetting("PASSWORD_RESET_URL", ResetLinkBase);
        builder.UseSetting("WISHLIST_SHARE_URL", WishlistLinkBase);
        builder.UseSetting("GEOIP_COUNTRY_HEADER", CountryHeader);
        // Production launches with no tax; the tests run with 7.5% Nigeria VAT so the tax paths are exercised.
        builder.UseSetting("PRICING_DEFAULT_VAT_BPS", "750");
        // Dispatch tests run the sweep themselves with a chosen clock.
        builder.UseSetting("DISPATCH_SWEEP_SECONDS", "0");
        // Retention tests run the design idea sweep themselves with a chosen clock.
        builder.UseSetting("DESIGN_IDEA_SWEEP_MINUTES", "0");
        builder.UseSetting("HANDOVER_PHOTO_SWEEP_HOURS", "0");
        builder.UseSetting("ACCOUNT_DELETION_SWEEP_HOURS", "0");
        // Payout tests run the payout sweep themselves; new bank accounts can be paid at once (the hold is unit-tested).
        builder.UseSetting("PAYOUT_SWEEP_SECONDS", "0");
        builder.UseSetting("PAYOUT_NEW_ACCOUNT_HOLD_HOURS", "0");
        builder.UseSetting("PAYSTACK_SECRET_KEY", FakePaystack.SecretKey);
        builder.UseSetting("PAYSTACK_BASE_URL", "https://api.paystack.test");
        builder.UseSetting("GOOGLE_MAPS_API_KEY", FakeGoogleRoutes.ApiKey);
        builder.UseSetting("GOOGLE_ROUTES_BASE_URL", "https://routes.googleapis.test");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IObjectStorage>();
            services.AddSingleton<IObjectStorage>(Storage);
            services.RemoveAll<ITransactionalEmail>();
            services.AddSingleton<ITransactionalEmail>(Emails);
            services.AddHttpClient("paystack").ConfigurePrimaryHttpMessageHandler(() => new FakePaystackHandler(Paystack));
            services.AddHttpClient("google-maps").ConfigurePrimaryHttpMessageHandler(() => new FakeGoogleRoutesHandler(Routes));
            services.RemoveAll<IRiderLocations>();
            services.AddSingleton<IRiderLocations>(RiderLocations);
            services.RemoveAll<ILiveUpdates>();
            services.AddSingleton<ILiveUpdates>(LiveUpdates);
            services.RemoveAll<IDesignIdeaWorker>();
            services.AddSingleton<IDesignIdeaWorker>(DesignIdeaWorker);
        });
    }

    /// <summary>A client with no bearer token.</summary>
    public HttpClient CreateAnonymousClient() => CreateClient();

    /// <summary>
    /// A client signed in as a brand-new user of <paramref name="role"/> (Admin signs in as the bootstrap admin).
    /// Each call gives a different user, so tests never share data by accident.
    /// </summary>
    public async Task<TestUserClient> CreateClientAsync(string role)
    {
        var client = CreateClient();
        AuthResponse auth;

        if (role == TestRoles.Admin)
        {
            auth = await PostAuthAsync(client, "/api/auth/login", new LoginRequest(AdminEmail, Password));
        }
        else
        {
            var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@integration.test";
            auth = await PostAuthAsync(
                client, "/api/auth/register", new RegisterRequest(email, Password, $"Test {role}", role, null, await TermsForAsync(role)));
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return new TestUserClient(client, auth.UserId, auth.Role);
    }

    /// <summary>Signs in as the bootstrap admin through <paramref name="client"/> (its own device and country headers).</summary>
    public Task<HttpResponseMessage> LoginAdminAsync(HttpClient client) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, Password));

    /// <summary>The current legal documents a new user of <paramref name="role"/> must accept at sign-up.</summary>
    public async Task<IReadOnlyList<TermsReference>> TermsForAsync(string role)
    {
        var documents = await CreateClient().GetFromJsonAsync<List<LegalDocumentResponse>>($"/api/legal/documents/current?role={role}");
        return documents!.Select(d => new TermsReference(d.Kind, d.Version)).ToList();
    }

    private static async Task<AuthResponse> PostAuthAsync<T>(HttpClient client, string path, T body)
    {
        var response = await client.PostAsJsonAsync(path, body);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    Task IAsyncLifetime.InitializeAsync() => _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

public sealed record TestUserClient(HttpClient Http, string UserId, string Role)
{
    /// <summary>Records the NDPA consent every scan needs, under the current policy version.</summary>
    public async Task GrantBodyScanConsentAsync()
    {
        var response = await Http.PostAsJsonAsync(
            "/api/users/me/consents",
            new GrantConsentRequest(ConsentPurposes.BodyScanProcessing, BodyScanPolicyVersion));
        response.EnsureSuccessStatusCode();
    }

    public const string BodyScanPolicyVersion = "2026-12-03";
}

public static class TestRoles
{
    public const string Customer = "Customer";
    public const string Tailor = "Tailor";
    public const string Rider = "Rider";
    public const string Admin = "Admin";

    public static readonly string[] All = [Customer, Tailor, Rider, Admin];
}
