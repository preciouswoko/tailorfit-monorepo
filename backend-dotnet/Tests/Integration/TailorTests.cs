using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T07: tailor profiles, photos, KYC documents and verification.</summary>
[Collection(IntegrationCollection.Name)]
public class TailorTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task A_tailor_creates_and_updates_their_profile()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        var before = await tailor.Http.GetAsync("/api/tailors/me");
        var created = await SaveAsync(tailor, Details(NewCity()));
        var updated = await SaveAsync(tailor, Details(NewCity()) with { BusinessName = "Adire House", LeadTimeDays = 14 });

        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal(tailor.UserId, created.UserId);
        Assert.Equal("Draft", created.Status);
        Assert.Equal(created.TailorId, updated.TailorId);
        Assert.Equal("Adire House", updated.BusinessName);
        Assert.Equal(14, updated.LeadTimeDays);
        Assert.Equal(["GovernmentId", "Portfolio"], updated.MissingKycDocuments);
    }

    [Fact]
    public async Task Social_handles_are_optional_kyc_evidence_for_admins_only()
    {
        var city = NewCity();
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var withSocial = Details(city) with { SocialHandles = new SocialHandlesDto("@ngozi.couture", "ngozi_c", null, null, "https://ngozi.example") };

        var saved = await SaveAsync(tailor, withSocial);
        var invalid = await tailor.Http.PutAsJsonAsync("/api/tailors/me", Details(city) with { SocialHandles = new SocialHandlesDto("instagram.com/ngozi", null, null, null, null) });
        await AddKycAsync(tailor, "GovernmentId");
        await AddKycAsync(tailor, "Portfolio");
        await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var review = await admin.Http.GetFromJsonAsync<TailorProfileResponse>($"/api/admin/tailors/{saved.TailorId}");
        await admin.Http.PostAsync($"/api/admin/tailors/{saved.TailorId}/verify", null);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var publicJson = await customer.Http.GetStringAsync($"/api/tailors/{saved.TailorId}");

        Assert.Equal("ngozi.couture", saved.SocialHandles.Instagram);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(new SocialHandlesDto("ngozi.couture", "ngozi_c", null, null, "https://ngozi.example"), review!.SocialHandles);
        Assert.DoesNotContain("ngozi.couture", publicJson);
    }

    [Theory]
    [InlineData("countryCode")]
    [InlineData("priceBand")]
    [InlineData("leadTimeDays")]
    [InlineData("latitude")]
    [InlineData("businessName")]
    public async Task Invalid_details_are_rejected(string field)
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var valid = Details(NewCity());
        var invalid = field switch
        {
            "countryCode" => valid with { Address = valid.Address with { CountryCode = "Nigeria" } },
            "priceBand" => valid with { PriceBand = "1" },
            "leadTimeDays" => valid with { LeadTimeDays = 0 },
            "latitude" => valid with { Latitude = 91 },
            _ => valid with { BusinessName = "  " },
        };

        var response = await tailor.Http.PutAsJsonAsync("/api/tailors/me", invalid);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_verified_tailors_are_visible_and_customers_never_see_private_details()
    {
        var city = NewCity();
        var tailor = await PendingTailorAsync(city);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var hiddenList = await BrowseAsync(customer, city);
        var hiddenProfile = await customer.Http.GetAsync($"/api/tailors/{tailor.Id}");
        var verify = await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var shownList = await BrowseAsync(customer, city);
        var shownProfile = await customer.Http.GetAsync($"/api/tailors/{tailor.Id}");
        var publicJson = await shownProfile.Content.ReadAsStringAsync();

        Assert.Equal(0, hiddenList.Total);
        Assert.Equal(HttpStatusCode.NotFound, hiddenProfile.StatusCode);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal(tailor.Id, Assert.Single(shownList.Items).TailorId);
        Assert.Equal(HttpStatusCode.OK, shownProfile.StatusCode);
        Assert.DoesNotContain("latitude", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("12 Broad Street", publicJson);
        Assert.DoesNotContain("kyc", publicJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(tailor.Client.UserId, publicJson);
    }

    [Fact]
    public async Task Submitting_needs_an_id_and_a_portfolio_and_locks_the_documents()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        await SaveAsync(tailor, Details(NewCity()));

        await AddKycAsync(tailor, "BusinessRegistration");
        var early = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        await AddKycAsync(tailor, "GovernmentId");
        await AddKycAsync(tailor, "Portfolio");
        var submit = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        var again = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        var addWhilePending = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest("Portfolio", "image/jpeg"));
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");

        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, addWhilePending.StatusCode);
        Assert.Equal("Pending", profile!.Status);
        Assert.Equal(3, profile.KycDocuments.Count);
        Assert.All(profile.KycDocuments, d => Assert.Null(d.DownloadUrl));
    }

    [Fact]
    public async Task Submitting_fails_while_a_document_upload_never_finished()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        await SaveAsync(tailor, Details(NewCity()));
        await AddKycAsync(tailor, "GovernmentId");
        var unfinished = await AddKycAsync(tailor, "Portfolio", finishUpload: false);

        var blocked = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        api.Storage.CompleteUpload(unfinished.UploadUrl);
        var submitted = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);

        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains(unfinished.DocumentId, await blocked.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
    }

    [Fact]
    public async Task A_verified_tailor_who_changes_name_or_address_is_hidden_until_approved_again()
    {
        var city = NewCity();
        var tailor = await PendingTailorAsync(city);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var bioOnly = await SaveAsync(tailor.Client, Details(city) with { Bio = "Now also bridal." });
        var renamed = await SaveAsync(tailor.Client, Details(city) with { BusinessName = "Totally Different Ltd" });
        var hidden = await customer.Http.GetAsync($"/api/tailors/{tailor.Id}");
        var adminInbox = await admin.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var shownAgain = await customer.Http.GetFromJsonAsync<TailorPublicProfile>($"/api/tailors/{tailor.Id}");

        Assert.Equal("Verified", bioOnly.Status);
        Assert.Equal("Pending", renamed.Status);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Contains(adminInbox!, n => n.Body.Contains(tailor.Id) && n.Title.Contains("re-verification"));
        Assert.Equal("Totally Different Ltd", shownAgain!.BusinessName);
    }

    [Fact]
    public async Task Admins_review_the_queue_with_document_links_and_the_tailor_is_told_the_outcome()
    {
        var tailor = await PendingTailorAsync(NewCity());
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var queue = await ReviewQueueAsync(admin);
        var detail = await admin.Http.GetFromJsonAsync<TailorProfileResponse>($"/api/admin/tailors/{tailor.Id}");
        var noReason = await admin.Http.PostAsJsonAsync($"/api/admin/tailors/{tailor.Id}/reject", new RejectTailorRequest(" "));
        var reject = await admin.Http.PostAsJsonAsync($"/api/admin/tailors/{tailor.Id}/reject", new RejectTailorRequest("ID photo is blurred"));
        var verifyRejected = await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var mine = await tailor.Client.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");
        var inbox = await tailor.Client.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");

        Assert.All(queue, item => Assert.Equal("Pending", item.Status));
        Assert.Contains(queue, item => item.TailorId == tailor.Id);
        Assert.Equal(queue.OrderBy(i => i.SubmittedAtUtc).Select(i => i.TailorId), queue.Select(i => i.TailorId));
        Assert.All(detail!.KycDocuments, d => Assert.StartsWith("https://storage.integration.test/get/kyc/", d.DownloadUrl));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, verifyRejected.StatusCode);
        Assert.Equal("Rejected", mine!.Status);
        Assert.Equal("ID photo is blurred", mine.RejectionReason);
        Assert.Contains(inbox!, n => n.Body.Contains("ID photo is blurred"));
    }

    [Fact]
    public async Task A_rejected_tailor_fixes_the_documents_and_resubmits()
    {
        var tailor = await PendingTailorAsync(NewCity());
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await admin.Http.PostAsJsonAsync($"/api/admin/tailors/{tailor.Id}/reject", new RejectTailorRequest("ID expired"));
        var oldId = (await tailor.Client.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me"))!
            .KycDocuments.First(d => d.Type == "GovernmentId");

        var remove = await tailor.Client.Http.DeleteAsync($"/api/tailors/me/kyc-documents/{oldId.DocumentId}");
        var blocked = await tailor.Client.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        await AddKycAsync(tailor.Client, "GovernmentId");
        var resubmit = await tailor.Client.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        var profile = await resubmit.Content.ReadFromJsonAsync<TailorProfileResponse>();

        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        Assert.Contains($"kyc/{tailor.Id}/{oldId.DocumentId}.pdf", api.Storage.DeletedKeys);
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, resubmit.StatusCode);
        Assert.Equal("Pending", profile!.Status);
        Assert.Null(profile.RejectionReason);
    }

    [Fact]
    public async Task Photos_have_a_limit_and_removal_deletes_the_stored_file()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        await SaveAsync(tailor, Details(NewCity()));

        var uploads = new List<PhotoUploadResponse>();
        for (var i = 0; i < 12; i++)
        {
            var response = await tailor.Http.PostAsJsonAsync("/api/tailors/me/photos", new PhotoUploadRequest("image/png"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            uploads.Add((await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!);
        }
        var thirteenth = await tailor.Http.PostAsJsonAsync("/api/tailors/me/photos", new PhotoUploadRequest("image/png"));
        var wrongType = await tailor.Http.PostAsJsonAsync("/api/tailors/me/photos", new PhotoUploadRequest("image/gif"));
        var remove = await tailor.Http.DeleteAsync($"/api/tailors/me/photos/{uploads[0].PhotoId}");
        var removeAgain = await tailor.Http.DeleteAsync($"/api/tailors/me/photos/{uploads[0].PhotoId}");
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");

        Assert.StartsWith("https://storage.integration.test/put/tailors/", uploads[0].UploadUrl);
        Assert.Equal(HttpStatusCode.Conflict, thirteenth.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongType.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removeAgain.StatusCode);
        Assert.Contains(api.Storage.DeletedKeys, k => k.Contains(uploads[0].PhotoId));
        Assert.Equal(11, profile!.Photos.Count);
    }

    [Fact]
    public async Task A_tailor_cannot_touch_another_tailors_photos_or_documents()
    {
        var owner = await PendingTailorAsync(NewCity());
        var photo = await owner.Client.Http.PostAsJsonAsync("/api/tailors/me/photos", new PhotoUploadRequest("image/jpeg"));
        var photoId = (await photo.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.PhotoId;
        var documentId = (await owner.Client.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me"))!.KycDocuments[0].DocumentId;
        var other = await api.CreateClientAsync(TestRoles.Tailor);
        await SaveAsync(other, Details(NewCity()));

        var photoAttempt = await other.Http.DeleteAsync($"/api/tailors/me/photos/{photoId}");
        var documentAttempt = await other.Http.DeleteAsync($"/api/tailors/me/kyc-documents/{documentId}");
        var adminView = await other.Http.GetAsync($"/api/admin/tailors/{owner.Id}");

        Assert.Equal(HttpStatusCode.NotFound, photoAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, documentAttempt.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, adminView.StatusCode);
    }

    [Fact]
    public async Task Racing_first_saves_create_one_profile()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            tailor.Http.PutAsJsonAsync("/api/tailors/me", Details(NewCity()))));
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(tailor.UserId, profile!.UserId);
    }

    [Fact]
    public async Task Browse_filters_by_city_country_and_price_band()
    {
        var city = NewCity();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        foreach (var band in new[] { "Budget", "Premium" })
        {
            var tailor = await PendingTailorAsync(city, band);
            await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        }
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var all = await BrowseAsync(customer, city.ToUpperInvariant());
        var premium = await BrowseAsync(customer, city, "&priceBand=premium");
        var otherCountry = await BrowseAsync(customer, city, "&countryCode=GB");
        var badBand = await customer.Http.GetAsync($"/api/tailors?city={city}&priceBand=Luxury");

        Assert.Equal(2, all.Total);
        Assert.Equal("Premium", Assert.Single(premium.Items).PriceBand);
        Assert.Equal(0, otherCountry.Total);
        Assert.Equal(HttpStatusCode.BadRequest, badBand.StatusCode);
    }

    private sealed record PendingTailor(TestUserClient Client, string Id);

    private async Task<PendingTailor> PendingTailorAsync(string city, string priceBand = "Standard")
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var profile = await SaveAsync(tailor, Details(city) with { PriceBand = priceBand });
        await AddKycAsync(tailor, "GovernmentId");
        await AddKycAsync(tailor, "Portfolio");
        var submit = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        return new PendingTailor(tailor, profile.TailorId);
    }

    private static async Task<TailorProfileResponse> SaveAsync(TestUserClient tailor, SaveTailorProfileRequest details)
    {
        var response = await tailor.Http.PutAsJsonAsync("/api/tailors/me", details);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<TailorProfileResponse>())!;
    }

    /// <summary>Reserves a KYC document and, unless told otherwise, finishes the upload to storage.</summary>
    private async Task<KycUploadResponse> AddKycAsync(TestUserClient tailor, string type, bool finishUpload = true)
    {
        var response = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = (await response.Content.ReadFromJsonAsync<KycUploadResponse>())!;
        if (finishUpload) api.Storage.CompleteUpload(upload.UploadUrl);
        return upload;
    }

    /// <summary>Every page of the Pending queue (other tests add to it too).</summary>
    private static async Task<List<TailorReviewSummary>> ReviewQueueAsync(TestUserClient admin)
    {
        var all = new List<TailorReviewSummary>();
        for (var page = 1; ; page++)
        {
            var response = (await admin.Http.GetFromJsonAsync<PagedResponse<TailorReviewSummary>>($"/api/admin/tailors?page={page}&pageSize=50"))!;
            all.AddRange(response.Items);
            if (all.Count >= response.Total || response.Items.Count == 0) return all;
        }
    }

    private static async Task<PagedResponse<TailorSummary>> BrowseAsync(TestUserClient user, string city, string extra = "") =>
        (await user.Http.GetFromJsonAsync<PagedResponse<TailorSummary>>($"/api/tailors?city={city}{extra}"))!;

    private static SaveTailorProfileRequest Details(string city) => new(
        "Ngozi Couture",
        "Bespoke agbada and kaftans.",
        new TailorAddressDto("12 Broad Street", city, "Lagos", "NG", "101001"),
        6.4541,
        3.3947,
        "Standard",
        7);

    private static string NewCity() => $"City{Guid.NewGuid():N}"[..20];
}
