using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T35: Admin-assisted tailor uploads and interactive pop-up questionnaires.</summary>
[Collection(IntegrationCollection.Name)]
public class OpsSupportQuestionnaireTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Admin_can_upload_photos_kyc_and_publish_design_for_a_tailor()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        var profileResp = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            "Admin Assisted Studio", "Bespoke menswear",
            new TailorAddressDto("5 Victoria Island", "Lagos", "Lagos", "NG", null),
            6.43, 3.42, "Standard", 7));
        Assert.Equal(HttpStatusCode.OK, profileResp.StatusCode);
        var profile = (await profileResp.Content.ReadFromJsonAsync<TailorProfileResponse>())!;

        // Admin uploads studio photo
        var photoResp = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{profile.TailorId}/photos", new PhotoUploadRequest("image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, photoResp.StatusCode);
        var photo = (await photoResp.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        api.Storage.CompleteUpload(photo.UploadUrl);

        // Admin uploads KYC document
        var kycResp = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{profile.TailorId}/kyc-documents", new KycUploadRequest("GovernmentId", "application/pdf"));
        Assert.Equal(HttpStatusCode.Created, kycResp.StatusCode);
        var kyc = (await kycResp.Content.ReadFromJsonAsync<KycUploadResponse>())!;
        api.Storage.CompleteUpload(kyc.UploadUrl);

        // Admin creates draft design, uploads photo, publishes it
        var createDesign = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{profile.TailorId}/designs",
            new SaveDesignRequest("Senator Classic", "Crisp cotton senator", "Senator", 45_000_00, 7, true));
        Assert.Equal(HttpStatusCode.Created, createDesign.StatusCode);
        var design = (await createDesign.Content.ReadFromJsonAsync<DesignResponse>())!;

        var dPhotoResp = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{profile.TailorId}/designs/{design.DesignId}/photos",
            new PhotoUploadRequest("image/png"));
        Assert.Equal(HttpStatusCode.Created, dPhotoResp.StatusCode);
        var dPhoto = (await dPhotoResp.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        api.Storage.CompleteUpload(dPhoto.UploadUrl);

        var publishResp = await admin.Http.PostAsync(
            $"/api/admin/tailors/{profile.TailorId}/designs/{design.DesignId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, publishResp.StatusCode);
        var published = (await publishResp.Content.ReadFromJsonAsync<DesignResponse>())!;
        Assert.Equal("Published", published.Status);

        var listDesigns = await admin.Http.GetFromJsonAsync<PagedResponse<DesignResponse>>(
            $"/api/admin/tailors/{profile.TailorId}/designs");
        Assert.Contains(listDesigns!.Items, d => d.DesignId == design.DesignId);

        // Admin can delete photo & KYC
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.Http.DeleteAsync($"/api/admin/tailors/{profile.TailorId}/photos/{photo.PhotoId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.Http.DeleteAsync($"/api/admin/tailors/{profile.TailorId}/kyc-documents/{kyc.DocumentId}")).StatusCode);
    }

    [Fact]
    public async Task Questionnaire_popup_collects_responses_auto_dismisses_and_aggregates_for_admin()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var rider = await api.CreateClientAsync(TestRoles.Rider);

        var createResp = await admin.Http.PostAsJsonAsync("/api/admin/content/popups", new SavePopupCampaignRequest(
            Name: "Rider Feedback Q4",
            ImageObjectKey: null,
            TargetAudience: "All",
            TargetUserIds: null,
            Title: "Help us improve TailorFit",
            Body: "Takes 30 seconds.",
            CtaLabel: "Send feedback",
            CtaRoute: null,
            StartsAtUtc: null,
            EndsAtUtc: null,
            IsActive: true,
            Kind: "Questionnaire",
            Questions:
            [
                new PopupQuestionDto("q1", "Overall rating", "Rating", [], true),
                new PopupQuestionDto("q2", "Best feature", "SingleChoice", ["Measurements", "Delivery"], true),
                new PopupQuestionDto("q3", "Comments", "Text", [], false),
            ]));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<PopupCampaignResponse>())!;
        Assert.Equal("Questionnaire", created.Kind);

        // Customer responds
        var r1 = await customer.Http.PostAsJsonAsync($"/api/content/popups/{created.PopupId}/respond",
            new SubmitPopupResponseRequest([
                new PopupAnswerDto("q1", RatingValue: 5),
                new PopupAnswerDto("q2", SelectedOptions: ["Measurements"]),
                new PopupAnswerDto("q3", TextValue: "Love the fit!"),
            ]));
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);

        // Duplicate response rejected with 409
        var dup = await customer.Http.PostAsJsonAsync($"/api/content/popups/{created.PopupId}/respond",
            new SubmitPopupResponseRequest([
                new PopupAnswerDto("q1", RatingValue: 4),
                new PopupAnswerDto("q2", SelectedOptions: ["Delivery"]),
            ]));
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        // Auto-dismissed from customer's active popups
        var custPopups = await customer.Http.GetFromJsonAsync<List<PopupCampaignResponse>>("/api/content/popups/me");
        Assert.DoesNotContain(custPopups!, p => p.PopupId == created.PopupId);

        // Rider responds
        var r2 = await rider.Http.PostAsJsonAsync($"/api/content/popups/{created.PopupId}/respond",
            new SubmitPopupResponseRequest([
                new PopupAnswerDto("q1", RatingValue: 3),
                new PopupAnswerDto("q2", SelectedOptions: ["Delivery"]),
            ]));
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);

        // Admin inspects aggregated summary
        var summary = await admin.Http.GetFromJsonAsync<PopupResponsesSummaryResponse>(
            $"/api/admin/content/popups/{created.PopupId}/responses");
        Assert.NotNull(summary);
        Assert.Equal(2, summary!.TotalResponses);
        var ratingAgg = summary.Questions.First(q => q.QuestionId == "q1");
        Assert.Equal(4.0, ratingAgg.AverageRating);
        var choiceAgg = summary.Questions.First(q => q.QuestionId == "q2");
        Assert.Equal(1, choiceAgg.OptionCounts["Measurements"]);
        Assert.Equal(1, choiceAgg.OptionCounts["Delivery"]);

        // Cleanup
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.Http.DeleteAsync($"/api/admin/content/popups/{created.PopupId}")).StatusCode);
    }
}
