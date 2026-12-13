using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T32: Admin-managed onboarding image slides and targeted in-app popups.</summary>
[Collection(IntegrationCollection.Name)]
public class AppContentTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Admin_uploads_onboarding_slides_and_public_endpoint_returns_active_ordered_list()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var anon = api.CreateClient();

        var upload1 = await (await admin.Http.PostAsJsonAsync(
            "/api/admin/content/onboarding/upload-url", new ContentUploadUrlRequest("image/png")))
            .Content.ReadFromJsonAsync<ContentUploadUrlResponse>();
        api.Storage.CompleteUpload(upload1!.UploadUrl);

        var upload2 = await (await admin.Http.PostAsJsonAsync(
            "/api/admin/content/onboarding/upload-url", new ContentUploadUrlRequest("image/jpeg")))
            .Content.ReadFromJsonAsync<ContentUploadUrlResponse>();
        api.Storage.CompleteUpload(upload2!.UploadUrl);

        var s2Resp = await admin.Http.PostAsJsonAsync("/api/admin/content/onboarding",
            new SaveOnboardingSlideRequest(upload2.ObjectKey, null, null, null, SortOrder: 20, IsActive: true));
        Assert.Equal(HttpStatusCode.Created, s2Resp.StatusCode);
        var s2 = (await s2Resp.Content.ReadFromJsonAsync<OnboardingSlideResponse>())!;

        var s1Resp = await admin.Http.PostAsJsonAsync("/api/admin/content/onboarding",
            new SaveOnboardingSlideRequest(upload1.ObjectKey, "Precision Fit", "Measure Easily", "From your phone.", SortOrder: 10, IsActive: true));
        Assert.Equal(HttpStatusCode.Created, s1Resp.StatusCode);
        var s1 = (await s1Resp.Content.ReadFromJsonAsync<OnboardingSlideResponse>())!;

        var hiddenResp = await admin.Http.PostAsJsonAsync("/api/admin/content/onboarding",
            new SaveOnboardingSlideRequest(upload1.ObjectKey, null, "Hidden Slide", null, SortOrder: 1, IsActive: false));
        Assert.Equal(HttpStatusCode.Created, hiddenResp.StatusCode);
        var hidden = (await hiddenResp.Content.ReadFromJsonAsync<OnboardingSlideResponse>())!;

        var publicSlides = await anon.GetFromJsonAsync<List<OnboardingSlideResponse>>("/api/content/onboarding");
        Assert.NotNull(publicSlides);
        var idx1 = publicSlides!.FindIndex(s => s.SlideId == s1.SlideId);
        var idx2 = publicSlides.FindIndex(s => s.SlideId == s2.SlideId);
        Assert.True(idx1 >= 0 && idx2 > idx1);
        Assert.DoesNotContain(publicSlides, s => s.SlideId == hidden.SlideId);
        Assert.All(publicSlides, s => Assert.Null(s.ImageObjectKey));

        // Cleanup created slides so other tests stay isolated.
        foreach (var id in new[] { s1.SlideId, s2.SlideId, hidden.SlideId })
            Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.DeleteAsync($"/api/admin/content/onboarding/{id}")).StatusCode);
    }

    [Fact]
    public async Task Targeted_popups_reach_only_matching_users_and_dismiss_once_per_user()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var rider = await api.CreateClientAsync(TestRoles.Rider);

        var upload = await (await admin.Http.PostAsJsonAsync(
            "/api/admin/content/popups/upload-url", new ContentUploadUrlRequest("image/png")))
            .Content.ReadFromJsonAsync<ContentUploadUrlResponse>();
        api.Storage.CompleteUpload(upload!.UploadUrl);

        var custPopupResp = await admin.Http.PostAsJsonAsync("/api/admin/content/popups", new SavePopupCampaignRequest(
            "Customer Festive Offer",
            upload.ObjectKey,
            "Customer",
            null,
            "Holiday Bespoke Drop",
            "Book your festive outfit early.",
            "Drop a design",
            "/customer/custom-requests/new",
            null,
            null,
            IsActive: true));
        Assert.Equal(HttpStatusCode.Created, custPopupResp.StatusCode);
        var custPopup = (await custPopupResp.Content.ReadFromJsonAsync<PopupCampaignResponse>())!;

        var specificPopupResp = await admin.Http.PostAsJsonAsync("/api/admin/content/popups", new SavePopupCampaignRequest(
            "Rider VIP Bonus",
            upload.ObjectKey,
            "SpecificUsers",
            [rider.UserId],
            null,
            null,
            null,
            null,
            null,
            null,
            IsActive: true));
        Assert.Equal(HttpStatusCode.Created, specificPopupResp.StatusCode);
        var specificPopup = (await specificPopupResp.Content.ReadFromJsonAsync<PopupCampaignResponse>())!;

        // Customer sees Customer popup, NOT Rider specific popup.
        var customerPopups = await customer.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/content/popups/me");
        Assert.Contains(customerPopups!, p => p.PopupId == custPopup.PopupId);
        Assert.DoesNotContain(customerPopups!, p => p.PopupId == specificPopup.PopupId);

        // Tailor sees neither.
        var tailorPopups = await tailor.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/content/popups/me");
        Assert.DoesNotContain(tailorPopups!, p => p.PopupId == custPopup.PopupId);
        Assert.DoesNotContain(tailorPopups!, p => p.PopupId == specificPopup.PopupId);

        // Targeted rider sees the SpecificUsers popup.
        var riderPopups = await rider.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/content/popups/me");
        Assert.Contains(riderPopups!, p => p.PopupId == specificPopup.PopupId);

        // Customer dismisses their popup (idempotent) and no longer receives it.
        Assert.Equal(HttpStatusCode.NoContent,
            (await customer.Http.PostAsync($"/api/content/popups/{custPopup.PopupId}/dismiss", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await customer.Http.PostAsync($"/api/content/popups/{custPopup.PopupId}/dismiss", null)).StatusCode);

        var afterDismiss = await customer.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/content/popups/me");
        Assert.DoesNotContain(afterDismiss!, p => p.PopupId == custPopup.PopupId);

        var adminList = await admin.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/admin/content/popups");
        var listed = Assert.Single(adminList!, p => p.PopupId == custPopup.PopupId);
        Assert.Equal(1, listed.DismissalCount);

        // Cleanup.
        foreach (var id in new[] { custPopup.PopupId, specificPopup.PopupId })
            Assert.Equal(HttpStatusCode.NoContent, (await admin.Http.DeleteAsync($"/api/admin/content/popups/{id}")).StatusCode);
    }
}
