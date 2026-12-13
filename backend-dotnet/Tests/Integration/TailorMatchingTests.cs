using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T30: Custom-order tailor matching ranking, radius widening, filters, privacy and admin settings.</summary>
[Collection(IntegrationCollection.Name)]
public class TailorMatchingTests(TailorFitApiFactory api)
{
    // Each test uses an isolated remote coordinate island so parallel/shared DB tests never cross-contaminate.
    private static int _islandSeed;
    private static (double Lat, double Lng) NextOrigin()
    {
        var n = Interlocked.Increment(ref _islandSeed);
        // Spread origins across safe mid-latitude grid points ~500+ km apart.
        return (-15.0 - (n % 5) * 6.0, -50.0 + (n / 5) * 8.0);
    }

    [Fact]
    public async Task Unverified_and_blacklisted_tailors_never_appear_and_response_omits_private_location()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var verified = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Verified Atelier");
        var unverified = await CreateTailorAsync(lat + 0.005, lng, verify: false, name: "Pending Atelier");
        var blacklisted = await CreateTailorAsync(lat + 0.002, lng, verify: true, name: "Blocked Atelier");

        // Blacklist the third tailor's email after verification.
        var blResp = await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist", new CreateBlacklistEntryRequest(
            "Email", blacklisted.Email, "Fraudulent fabric handling", "Case #301"));
        Assert.Equal(HttpStatusCode.Created, blResp.StatusCode);

        var rawJson = await customer.Http.GetStringAsync(MatchUrl(lat, lng));
        var results = JsonSerializer.Deserialize<TailorMatchResults>(rawJson, JsonOptions)!;

        var match = Assert.Single(results.Items);
        Assert.Equal(verified.TailorId, match.TailorId);
        Assert.DoesNotContain(results.Items, x => x.TailorId == unverified.TailorId);
        Assert.DoesNotContain(results.Items, x => x.TailorId == blacklisted.TailorId);
        Assert.DoesNotContain("Secret Street", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("latitude", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("longitude", rawJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Category_filter_requires_published_design_and_neededBy_drops_slow_tailors()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var fastAgbada = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Fast Agbada", leadTimeDays: 5);
        await AddDesignAsync(fastAgbada.Client, "Agbada", publish: true);

        var slowAgbada = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Slow Agbada", leadTimeDays: 25);
        await AddDesignAsync(slowAgbada.Client, "Agbada", publish: true);

        var draftOnly = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Draft Only", leadTimeDays: 4);
        await AddDesignAsync(draftOnly.Client, "Agbada", publish: false);

        var gownTailor = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Gown House", leadTimeDays: 4);
        await AddDesignAsync(gownTailor.Client, "Gown", publish: true);

        var neededBy = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var filtered = await customer.Http.GetFromJsonAsync<TailorMatchResults>(
            MatchUrl(lat, lng, $"&category=Agbada&neededBy={neededBy}"));

        var match = Assert.Single(filtered!.Items);
        Assert.Equal(fastAgbada.TailorId, match.TailorId);
        Assert.True(match.MatchedCategory);

        // Invalid parameters return 400.
        var pastDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync(MatchUrl(lat, lng, $"&neededBy={pastDate}"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/tailors/matches?latitude=95&longitude=3")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/tailors/matches")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync(MatchUrl(lat, lng, "&category=Spacesuit"))).StatusCode);
    }

    [Fact]
    public async Task Price_band_reorders_without_filtering_and_pageSize_one_is_stable()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var budget = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Budget House", priceBand: "Budget", leadTimeDays: 7);
        var premium = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Premium House", priceBand: "Premium", leadTimeDays: 7);

        var preferPremium = await customer.Http.GetFromJsonAsync<TailorMatchResults>(
            MatchUrl(lat, lng, "&priceBand=Premium"));
        Assert.Equal(2, preferPremium!.Total);
        Assert.Equal(premium.TailorId, preferPremium.Items[0].TailorId);
        Assert.Equal(budget.TailorId, preferPremium.Items[1].TailorId);

        var preferBudget = await customer.Http.GetFromJsonAsync<TailorMatchResults>(
            MatchUrl(lat, lng, "&priceBand=Budget"));
        Assert.Equal(2, preferBudget!.Total);
        Assert.Equal(budget.TailorId, preferBudget.Items[0].TailorId);
        Assert.Equal(premium.TailorId, preferBudget.Items[1].TailorId);

        var page1 = await customer.Http.GetFromJsonAsync<TailorMatchResults>(
            MatchUrl(lat, lng, "&priceBand=Budget&page=1&pageSize=1"));
        var page2 = await customer.Http.GetFromJsonAsync<TailorMatchResults>(
            MatchUrl(lat, lng, "&priceBand=Budget&page=2&pageSize=1"));
        Assert.Equal(budget.TailorId, Assert.Single(page1!.Items).TailorId);
        Assert.Equal(premium.TailorId, Assert.Single(page2!.Items).TailorId);
    }

    [Fact]
    public async Task Radius_widens_when_too_few_tailors_are_near()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        // ~33 km north (0.3 deg latitude) -> outside default 10 km startRadius, inside 40 km widened radius.
        var far = await CreateTailorAsync(lat + 0.30, lng, verify: true, name: "Far Atelier");

        var results = await customer.Http.GetFromJsonAsync<TailorMatchResults>(MatchUrl(lat, lng));
        Assert.NotNull(results);
        Assert.True(results.Widened);
        Assert.Equal(80, results.SearchedRadiusKm);
        Assert.Contains(results.Items, x => x.TailorId == far.TailorId);
    }

    [Fact]
    public async Task Changing_weights_changes_order_and_admin_put_is_audited_and_validated()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        // Near tailor (~1.1 km) with low 2-star ratings (3+ ratings).
        var nearLow = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Near Low", leadTimeDays: 10);
        var nearDesign = await AddDesignAsync(nearLow.Client, "Kaftan", publish: true);
        await RecordRatingsAsync(nearDesign.DesignId, [2, 2, 2, 2]);

        // Further tailor (~8.8 km, still inside 10 km) with 5-star ratings (4 ratings).
        var farHigh = await CreateTailorAsync(lat + 0.08, lng, verify: true, name: "Far High", leadTimeDays: 10);
        var farDesign = await AddDesignAsync(farHigh.Client, "Kaftan", publish: true);
        await RecordRatingsAsync(farDesign.DesignId, [5, 5, 5, 5]);

        await WithDefaultSettingsRestoredAsync(admin, async () =>
        {
            // Invalid PUT rejected (all zero weights, missing reason).
            var allZero = await admin.Http.PutAsJsonAsync("/api/admin/tailor-matching/settings",
                new SaveTailorMatchingSettingsRequest(0, 0, 0, 0, 10, 80, 5, 60, "bad"));
            Assert.Equal(HttpStatusCode.BadRequest, allZero.StatusCode);

            var noReason = await admin.Http.PutAsJsonAsync("/api/admin/tailor-matching/settings",
                new SaveTailorMatchingSettingsRequest(100, 0, 0, 0, 10, 80, 5, 60, "  "));
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);

            // Distance-heavy weights -> Near Low wins.
            var distanceHeavy = await admin.Http.PutAsJsonAsync("/api/admin/tailor-matching/settings",
                new SaveTailorMatchingSettingsRequest(100, 0, 0, 0, 10, 80, 1, 60, "Test distance first"));
            Assert.Equal(HttpStatusCode.OK, distanceHeavy.StatusCode);
            var savedDistance = await distanceHeavy.Content.ReadFromJsonAsync<TailorMatchingSettingsResponse>();
            Assert.Equal(admin.UserId, savedDistance!.UpdatedByUserId);

            var byDistance = await customer.Http.GetFromJsonAsync<TailorMatchResults>(MatchUrl(lat, lng));
            Assert.Equal(nearLow.TailorId, byDistance!.Items[0].TailorId);

            // Rating-heavy weights -> Far High wins.
            var ratingHeavy = await admin.Http.PutAsJsonAsync("/api/admin/tailor-matching/settings",
                new SaveTailorMatchingSettingsRequest(0, 100, 0, 0, 10, 80, 1, 60, "Test rating first"));
            Assert.Equal(HttpStatusCode.OK, ratingHeavy.StatusCode);

            var byRating = await customer.Http.GetFromJsonAsync<TailorMatchResults>(MatchUrl(lat, lng));
            Assert.Equal(farHigh.TailorId, byRating!.Items[0].TailorId);
            Assert.Equal(5.0, byRating.Items[0].AverageRating);
            Assert.Equal(4, byRating.Items[0].RatingCount);

            // Verify audit log recorded the change.
            var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
                $"/api/admin/audit?action={AuditActions.TailorMatchingSettingsChanged}&subjectType={AuditSubjectTypes.TailorMatchingSettings}");
            Assert.NotNull(audit);
            Assert.Contains(audit.Items, e => e.Details.Contains("Test rating first"));
        });
    }

    [Fact]
    public async Task Non_customer_receives_403_on_matches_endpoint()
    {
        var (lat, lng) = NextOrigin();
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await tailor.Http.GetAsync(MatchUrl(lat, lng))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.Http.GetAsync(MatchUrl(lat, lng))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Http.GetAsync(MatchUrl(lat, lng))).StatusCode);
    }

    private async Task WithDefaultSettingsRestoredAsync(TestUserClient admin, Func<Task> action)
    {
        try
        {
            await action();
        }
        finally
        {
            await admin.Http.PutAsJsonAsync("/api/admin/tailor-matching/settings",
                new SaveTailorMatchingSettingsRequest(
                    TailorMatchingSettings.DefaultDistanceWeight,
                    TailorMatchingSettings.DefaultRatingWeight,
                    TailorMatchingSettings.DefaultPriceWeight,
                    TailorMatchingSettings.DefaultLeadTimeWeight,
                    TailorMatchingSettings.DefaultStartRadiusKm,
                    TailorMatchingSettings.DefaultMaxRadiusKm,
                    TailorMatchingSettings.DefaultMinResults,
                    TailorMatchingSettings.DefaultMaxLeadTimeDays,
                    "Restore defaults after test"));
        }
    }

    private async Task<(TestUserClient Client, string TailorId, string Email)> CreateTailorAsync(
        double lat,
        double lng,
        bool verify,
        string name,
        string priceBand = "Standard",
        int leadTimeDays = 7)
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var save = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            name,
            "Bespoke studio",
            new TailorAddressDto("42 Secret Street", "Lagos", "Lagos", "NG", "100001"),
            lat,
            lng,
            priceBand,
            leadTimeDays,
            null));
        save.EnsureSuccessStatusCode();
        var profile = (await save.Content.ReadFromJsonAsync<TailorProfileResponse>())!;

        if (verify)
        {
            foreach (var docType in new[] { "GovernmentId", "Portfolio" })
            {
                var docResp = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents",
                    new KycUploadRequest(docType, "application/pdf"));
                docResp.EnsureSuccessStatusCode();
                var doc = (await docResp.Content.ReadFromJsonAsync<KycUploadResponse>())!;
                api.Storage.CompleteUpload(doc.UploadUrl);
            }
            (await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null)).EnsureSuccessStatusCode();
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            (await admin.Http.PostAsync($"/api/admin/tailors/{profile.TailorId}/verify", null)).EnsureSuccessStatusCode();
        }

        var me = await tailor.Http.GetFromJsonAsync<JsonElement>("/api/users/me");
        var email = me.GetProperty("email").GetString()!;
        return (tailor, profile.TailorId, email);
    }

    private async Task<DesignResponse> AddDesignAsync(TestUserClient tailor, string category, bool publish)
    {
        var createdResp = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs",
            new SaveDesignRequest($"{category} Piece", "Custom work", category, 45_000_00, 7, true));
        createdResp.EnsureSuccessStatusCode();
        var created = (await createdResp.Content.ReadFromJsonAsync<DesignResponse>())!;

        var photoResp = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{created.DesignId}/photos",
            new PhotoUploadRequest("image/jpeg"));
        photoResp.EnsureSuccessStatusCode();
        var photo = (await photoResp.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        api.Storage.CompleteUpload(photo.UploadUrl);

        if (publish)
        {
            var pub = await tailor.Http.PostAsync($"/api/tailors/me/designs/{created.DesignId}/publish", null);
            pub.EnsureSuccessStatusCode();
            return (await pub.Content.ReadFromJsonAsync<DesignResponse>())!;
        }
        return created;
    }

    private async Task RecordRatingsAsync(string designId, int[] stars)
    {
        using var scope = api.Services.CreateScope();
        var catalogue = scope.ServiceProvider.GetRequiredService<IDesignCatalogue>();
        foreach (var s in stars)
            await catalogue.RecordRatingAsync(designId, s);
    }

    private static string MatchUrl(double lat, double lng, string extra = "") =>
        FormattableString.Invariant($"/api/tailors/matches?latitude={lat:F6}&longitude={lng:F6}{extra}");

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
}
