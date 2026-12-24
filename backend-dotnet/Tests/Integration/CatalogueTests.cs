using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Tailor catalogue of designs: CRUD, photos, publishing, browse, search and best sellers (T09).</summary>
[Collection(IntegrationCollection.Name)]
public class CatalogueTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task A_tailor_adds_a_draft_that_customers_only_see_once_published_with_a_photo()
    {
        var city = NewCity();
        var (tailor, tailorId) = await VerifiedTailorAsync(city);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var created = await CreateAsync(tailor, Agbada());
        Assert.Equal("Draft", created.Status);
        Assert.Equal("NGN", created.Currency);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/designs/{created.DesignId}")).StatusCode);

        var noPhoto = await tailor.Http.PostAsync($"/api/tailors/me/designs/{created.DesignId}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, noPhoto.StatusCode);

        var upload = await AddPhotoAsync(tailor, created.DesignId, finish: false);
        var unfinished = await tailor.Http.PostAsync($"/api/tailors/me/designs/{created.DesignId}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, unfinished.StatusCode);
        api.Storage.CompleteUpload(upload.UploadUrl);

        var published = await PublishAsync(tailor, created.DesignId);
        Assert.Equal("Published", published.Status);
        Assert.NotNull(published.PublishedAtUtc);

        var detail = await customer.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{created.DesignId}");
        Assert.Equal(tailorId, detail!.TailorId);
        Assert.Equal(city, detail.TailorCity);
        Assert.Equal(Agbada().PriceMinor, detail.PriceMinor);
        Assert.Single(detail.Photos);
        Assert.NotNull(detail.CoverPhotoUrl);

        var browse = await BrowseAsync(customer, $"city={city}");
        Assert.Equal(created.DesignId, Assert.Single(browse.Items).DesignId);
    }

    [Fact]
    public async Task Designs_of_unverified_tailors_never_show()
    {
        var city = NewCity();
        var tailor = await ProfileOnlyTailorAsync(city);
        var design = await CreateAsync(tailor, Agbada());
        await AddPhotoAsync(tailor, design.DesignId);
        await PublishAsync(tailor, design.DesignId);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/designs/{design.DesignId}")).StatusCode);
        Assert.Empty((await BrowseAsync(customer, $"city={city}")).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/tailors/{design.TailorId}/designs")).StatusCode);
    }

    [Fact]
    public async Task Details_are_validated()
    {
        var tailor = await ProfileOnlyTailorAsync(NewCity());

        var cases = new[]
        {
            Agbada() with { Title = " " },
            Agbada() with { Category = "Hat" },
            Agbada() with { PriceMinor = 99 },
            Agbada() with { PriceMinor = null },
            Agbada() with { TurnaroundDays = 0 },
            Agbada() with { TurnaroundDays = 121 },
            Agbada() with { IsAvailable = null },
        };
        foreach (var request in cases)
        {
            var response = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_tailor_without_a_profile_is_told_to_create_one()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        var response = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", Agbada());

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Tailors_only_reach_their_own_designs()
    {
        var (owner, _) = await VerifiedTailorAsync(NewCity());
        var other = await ProfileOnlyTailorAsync(NewCity());
        var design = await CreateAsync(owner, Agbada());

        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.GetAsync($"/api/tailors/me/designs/{design.DesignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.PutAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}", Agbada())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.DeleteAsync($"/api/tailors/me/designs/{design.DesignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.PostAsJsonAsync(
            $"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/jpeg"))).StatusCode);
        var otherList = await other.Http.GetFromJsonAsync<PagedResponse<DesignResponse>>("/api/tailors/me/designs");
        Assert.DoesNotContain(otherList!.Items, d => d.DesignId == design.DesignId);
    }

    [Fact]
    public async Task Editing_archiving_and_removing_the_last_photo()
    {
        var city = NewCity();
        var (tailor, _) = await VerifiedTailorAsync(city);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var design = await PublishedAsync(tailor, Agbada());
        var keep = await PublishedAsync(tailor, Agbada() with { Title = "Kaftan set", Category = "Kaftan" });

        var edited = await tailor.Http.PutAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}", Agbada() with { PriceMinor = 200_000_00 });
        var editedDesign = (await edited.Content.ReadFromJsonAsync<DesignResponse>())!;
        Assert.Equal("Published", editedDesign.Status);
        Assert.Equal(200_000_00, editedDesign.PriceMinor);

        var photoId = Assert.Single(editedDesign.Photos).PhotoId;
        Assert.Equal(HttpStatusCode.NoContent, (await tailor.Http.DeleteAsync($"/api/tailors/me/designs/{design.DesignId}/photos/{photoId}")).StatusCode);
        var afterPhoto = await tailor.Http.GetFromJsonAsync<DesignResponse>($"/api/tailors/me/designs/{design.DesignId}");
        Assert.Equal("Draft", afterPhoto!.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/designs/{design.DesignId}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await tailor.Http.DeleteAsync($"/api/tailors/me/designs/{keep.DesignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tailor.Http.GetAsync($"/api/tailors/me/designs/{keep.DesignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/designs/{keep.DesignId}")).StatusCode);

        var unpublished = await PublishedAsync(tailor, Agbada() with { Title = "Senator" });
        var draft = await tailor.Http.PostAsync($"/api/tailors/me/designs/{unpublished.DesignId}/unpublish", null);
        Assert.Equal("Draft", (await draft.Content.ReadFromJsonAsync<DesignResponse>())!.Status);
        Assert.Empty((await BrowseAsync(customer, $"city={city}")).Items);
    }

    [Fact]
    public async Task A_design_holds_at_most_four_photos()
    {
        var tailor = await ProfileOnlyTailorAsync(NewCity());
        var design = await CreateAsync(tailor, Agbada());
        for (var i = 0; i < 4; i++) await AddPhotoAsync(tailor, design.DesignId);

        var fifth = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/png"));
        var badType = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/gif"));

        Assert.Equal(HttpStatusCode.Conflict, fifth.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
    }

    [Fact]
    public async Task A_design_can_optionally_have_one_video_that_customers_can_watch()
    {
        var city = NewCity();
        var (tailor, _) = await VerifiedTailorAsync(city);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var design = await PublishedAsync(tailor, Agbada());

        var before = await customer.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{design.DesignId}");
        Assert.Null(before!.VideoUrl);

        var badVideo = await tailor.Http.PostAsJsonAsync(
            $"/api/tailors/me/designs/{design.DesignId}/video", new VideoUploadRequest("video/avi"));
        Assert.Equal(HttpStatusCode.BadRequest, badVideo.StatusCode);

        var upload = await tailor.Http.PostAsJsonAsync(
            $"/api/tailors/me/designs/{design.DesignId}/video", new VideoUploadRequest("video/mp4"));
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var ticket = (await upload.Content.ReadFromJsonAsync<VideoUploadResponse>())!;

        // Until the file has arrived, customers aren't offered a video that can't play.
        var uploading = await customer.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{design.DesignId}");
        Assert.Null(uploading!.VideoUrl);
        api.Storage.CompleteUpload(ticket.UploadUrl);

        var detail = await customer.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{design.DesignId}");
        Assert.NotNull(detail!.VideoUrl);

        var browse = await BrowseAsync(customer, $"city={city}");
        Assert.True(Assert.Single(browse.Items).HasVideo);

        Assert.Equal(HttpStatusCode.NoContent, (await tailor.Http.DeleteAsync($"/api/tailors/me/designs/{design.DesignId}/video")).StatusCode);
        var afterDelete = await customer.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{design.DesignId}");
        Assert.Null(afterDelete!.VideoUrl);
    }

    [Fact]
    public async Task Browse_filters_searches_and_sorts()
    {
        var city = NewCity();
        var (tailor, tailorId) = await VerifiedTailorAsync(city, "Adaeze Bespoke");
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var cheap = await PublishedAsync(tailor, Agbada() with { Title = "Ankara shirt", Category = "Shirt", PriceMinor = 15_000_00, TurnaroundDays = 3 });
        var mid = await PublishedAsync(tailor, Agbada() with { Title = "Royal agbada", Description = "Hand embroidered", PriceMinor = 120_000_00, TurnaroundDays = 14 });
        var dear = await PublishedAsync(tailor, Agbada() with { Title = "Wedding gown", Category = "Bridal", PriceMinor = 900_000_00, TurnaroundDays = 30 });
        var unavailable = await PublishedAsync(tailor, Agbada() with { Title = "Sold out kaftan", Category = "Kaftan", IsAvailable = false });

        Assert.Equal([cheap.DesignId, mid.DesignId, dear.DesignId],
            (await BrowseAsync(customer, $"city={city}&sort=priceLow")).Items.Select(d => d.DesignId));
        Assert.Equal([dear.DesignId, mid.DesignId, cheap.DesignId],
            (await BrowseAsync(customer, $"city={city}&sort=priceHigh")).Items.Select(d => d.DesignId));
        Assert.Equal(mid.DesignId, Assert.Single((await BrowseAsync(customer, $"city={city}&search=EMBROIDERED")).Items).DesignId);
        Assert.Equal(3, (await BrowseAsync(customer, $"city={city}&search=adaeze")).Total);
        Assert.Equal(dear.DesignId, Assert.Single((await BrowseAsync(customer, $"city={city}&category=bridal")).Items).DesignId);
        Assert.Equal(mid.DesignId, Assert.Single((await BrowseAsync(customer, $"city={city}&minPrice=10000000&maxPrice=50000000")).Items).DesignId);
        Assert.Equal(cheap.DesignId, Assert.Single((await BrowseAsync(customer, $"city={city}&maxTurnaroundDays=7")).Items).DesignId);
        Assert.Equal(4, (await BrowseAsync(customer, $"city={city}&includeUnavailable=true")).Total);

        var profilePage = await customer.Http.GetFromJsonAsync<PagedResponse<DesignSummary>>($"/api/tailors/{tailorId}/designs");
        Assert.Equal(4, profilePage!.Total);
        Assert.Contains(profilePage.Items, d => d.DesignId == unavailable.DesignId && !d.IsAvailable);

        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/designs?sort=cheapest")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/designs?category=Hat")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/designs?minPrice=500&maxPrice=100")).StatusCode);
    }

    [Fact]
    public async Task Best_sellers_rank_by_completed_orders_then_rating_and_unavailable_designs_cannot_be_ordered()
    {
        var city = NewCity();
        var (tailor, _) = await VerifiedTailorAsync(city);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var one = await PublishedAsync(tailor, Agbada() with { Title = "One order" });
        var twoLow = await PublishedAsync(tailor, Agbada() with { Title = "Two orders, 3 stars" });
        var twoHigh = await PublishedAsync(tailor, Agbada() with { Title = "Two orders, 5 stars" });
        var paused = await PublishedAsync(tailor, Agbada() with { Title = "Paused", IsAvailable = false });

        using (var scope = api.Services.CreateScope())
        {
            var catalogue = scope.ServiceProvider.GetRequiredService<IDesignCatalogue>();
            await catalogue.RecordCompletedOrderAsync(one.DesignId);
            foreach (var id in new[] { twoLow.DesignId, twoHigh.DesignId, paused.DesignId })
            {
                await catalogue.RecordCompletedOrderAsync(id);
                await catalogue.RecordCompletedOrderAsync(id);
            }
            await catalogue.RecordCompletedOrderAsync(paused.DesignId);
            await catalogue.RecordRatingAsync(twoLow.DesignId, 3);
            await catalogue.RecordRatingAsync(twoHigh.DesignId, 5);
            await catalogue.RecordRatingAsync(twoHigh.DesignId, 4);

            Assert.Null(await catalogue.FindOrderableAsync(paused.DesignId));
            var orderable = await catalogue.FindOrderableAsync(one.DesignId);
            Assert.Equal(one.PriceMinor, orderable!.PriceMinor);
            Assert.Equal(tailor.UserId, orderable.TailorUserId);
        }

        var best = await customer.Http.GetFromJsonAsync<PagedResponse<DesignSummary>>($"/api/designs/best-sellers?city={city}");

        Assert.Equal([twoHigh.DesignId, twoLow.DesignId, one.DesignId], best!.Items.Select(d => d.DesignId));
        Assert.Equal(4.5, best.Items[0].AverageRating);
        Assert.Equal(2, best.Items[0].CompletedOrders);
    }

    private async Task<(TestUserClient Tailor, string TailorId)> VerifiedTailorAsync(string city, string businessName = "Catalogue Couture")
    {
        var tailor = await ProfileOnlyTailorAsync(city, businessName);
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");
        foreach (var type in new[] { "GovernmentId", "Portfolio" })
        {
            var upload = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
            api.Storage.CompleteUpload((await upload.Content.ReadFromJsonAsync<KycUploadResponse>())!.UploadUrl);
        }
        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null)).StatusCode);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsync($"/api/admin/tailors/{profile!.TailorId}/verify", null)).StatusCode);
        return (tailor, profile.TailorId);
    }

    private async Task<TestUserClient> ProfileOnlyTailorAsync(string city, string businessName = "Catalogue Couture")
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var saved = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            businessName, "Bespoke wear.", new TailorAddressDto("3 Marina", city, "Lagos", "NG", "101001"), 6.45, 3.39, "Standard", 7));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        return tailor;
    }

    private static async Task<DesignResponse> CreateAsync(TestUserClient tailor, SaveDesignRequest request)
    {
        var response = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DesignResponse>())!;
    }

    private async Task<PhotoUploadResponse> AddPhotoAsync(TestUserClient tailor, string designId, bool finish = true)
    {
        var response = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{designId}/photos", new PhotoUploadRequest("image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = (await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        if (finish) api.Storage.CompleteUpload(upload.UploadUrl);
        return upload;
    }

    private static async Task<DesignResponse> PublishAsync(TestUserClient tailor, string designId)
    {
        var response = await tailor.Http.PostAsync($"/api/tailors/me/designs/{designId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DesignResponse>())!;
    }

    private async Task<DesignResponse> PublishedAsync(TestUserClient tailor, SaveDesignRequest request)
    {
        var design = await CreateAsync(tailor, request);
        await AddPhotoAsync(tailor, design.DesignId);
        return await PublishAsync(tailor, design.DesignId);
    }

    private static async Task<PagedResponse<DesignSummary>> BrowseAsync(TestUserClient customer, string query) =>
        (await customer.Http.GetFromJsonAsync<PagedResponse<DesignSummary>>($"/api/designs?{query}"))!;

    private static SaveDesignRequest Agbada() =>
        new("Classic agbada", "Three-piece agbada with cap.", "Agbada", 85_000_00, 10, true);

    private static string NewCity() => $"City{Guid.NewGuid():N}"[..20];
}
