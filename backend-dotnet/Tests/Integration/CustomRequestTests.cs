using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T31: End-to-end custom design request, matched tailor board, quoting, and auto-accepted checkout.</summary>
[Collection(IntegrationCollection.Name)]
public class CustomRequestTests(TailorFitApiFactory api)
{
    private static int _islandSeed;
    private static (double Lat, double Lng) NextOrigin()
    {
        var n = Interlocked.Increment(ref _islandSeed);
        return (12.0 + (n % 5) * 4.0, -45.0 - (n / 5) * 6.0);
    }

    [Fact]
    public async Task Customer_posts_design_matched_tailors_quote_and_picking_one_creates_accepted_order()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor1 = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Royal Needle");
        var tailor2 = await CreateTailorAsync(lat + 0.02, lng, verify: true, name: "Lagos Atelier");
        var unverified = await CreateTailorAsync(lat + 0.005, lng, verify: false, name: "Unverified Studio");

        // 1. Customer creates draft custom request (hasMaterial = false).
        var createResp = await customer.Http.PostAsJsonAsync("/api/custom-requests", new CreateCustomRequestRequest(
            "Royal Velvet Agbada",
            "Three-piece navy velvet agbada with subtle gold embroidery around the neckline.",
            "Agbada",
            HasMaterial: false,
            NeededBy: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            Latitude: lat,
            Longitude: lng,
            City: "Lagos",
            CountryCode: "NG"));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var draft = await createResp.Content.ReadFromJsonAsync<CustomRequestDetailResponse>();
        Assert.NotNull(draft);
        Assert.Equal("Draft", draft!.Status);

        // Cannot publish before uploading a photo.
        var earlyPublish = await customer.Http.PostAsync($"/api/custom-requests/{draft.RequestId}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, earlyPublish.StatusCode);

        // 2. Upload photo & publish.
        var photoResp = await customer.Http.PostAsJsonAsync($"/api/custom-requests/{draft.RequestId}/photos",
            new CustomRequestPhotoUploadRequest("image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, photoResp.StatusCode);
        var uploadedPhoto = (await photoResp.Content.ReadFromJsonAsync<CustomRequestPhotoUploadResponse>())!;

        // The photo has a record but its file isn't in storage yet.
        var tooEarly = await customer.Http.PostAsync($"/api/custom-requests/{draft.RequestId}/publish", null);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);
        Assert.Contains("finished uploading", await tooEarly.Content.ReadAsStringAsync());
        api.Storage.CompleteUpload(uploadedPhoto.UploadUrl);

        var pubResp = await customer.Http.PostAsync($"/api/custom-requests/{draft.RequestId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, pubResp.StatusCode);
        var published = await pubResp.Content.ReadFromJsonAsync<PublishCustomRequestResponse>();
        Assert.NotNull(published);
        Assert.Equal("Open", published!.Request.Status);
        Assert.Equal(2, published.Request.MatchedTailorCount);

        // 3. Verified matched tailors see it on their board; unverified gets 409.
        var unverifiedBoard = await unverified.Client.Http.GetAsync("/api/custom-requests/board");
        Assert.Equal(HttpStatusCode.Conflict, unverifiedBoard.StatusCode);

        var boardJson = await tailor1.Client.Http.GetStringAsync("/api/custom-requests/board");
        Assert.DoesNotContain("latitude", boardJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("longitude", boardJson, StringComparison.OrdinalIgnoreCase);
        var board = JsonSerializer.Deserialize<PagedResponse<TailorCustomRequestItemResponse>>(boardJson, JsonOptions)!;
        var item = Assert.Single(board.Items, i => i.RequestId == draft.RequestId);
        Assert.False(item.HasMaterial);
        Assert.False(item.HasQuoted);

        // 4. Both tailors submit quotes.
        var q1Resp = await tailor1.Client.Http.PutAsJsonAsync($"/api/custom-requests/{draft.RequestId}/quotes/me",
            new SubmitCustomQuoteRequest("Includes plush navy velvet and hand-stitched gold motif.", 10, 95_000_00));
        Assert.Equal(HttpStatusCode.OK, q1Resp.StatusCode);
        var q1 = await q1Resp.Content.ReadFromJsonAsync<CustomRequestQuoteResponse>();
        Assert.NotNull(q1);

        var q2Resp = await tailor2.Client.Http.PutAsJsonAsync($"/api/custom-requests/{draft.RequestId}/quotes/me",
            new SubmitCustomQuoteRequest("Premium velvet with machine embroidery.", 7, 110_000_00));
        Assert.Equal(HttpStatusCode.OK, q2Resp.StatusCode);

        // Tailor 2 cannot see Tailor 1's quote when viewing request detail.
        var t2Detail = await tailor2.Client.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{draft.RequestId}");
        Assert.Single(t2Detail!.Quotes);
        Assert.Equal(tailor2.TailorId, t2Detail.Quotes[0].TailorId);

        // Customer sees both quotes.
        var customerDetail = await customer.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{draft.RequestId}");
        Assert.Equal(2, customerDetail!.Quotes.Count);

        // 5. Customer picks Tailor 1's quote and checks out (SelfPickup works without materialPickupAddress).
        var measResp = await customer.Http.PostAsJsonAsync("/api/measurements/sets", new
        {
            name = "My fit",
            values = new { chestCm = 102, waistCm = 86, hipCm = 100 }
        });
        Assert.Equal(HttpStatusCode.Created, measResp.StatusCode);
        var measSet = await measResp.Content.ReadFromJsonAsync<JsonElement>();
        var versionId = measSet.GetProperty("current").GetProperty("versionId").GetString()!;

        var deliveryAddr = new OrderAddressDto("14 Victoria Island", "Lagos", "Lagos", "NG", null, "+2348012345678", null, lat, lng);
        // Rejects materialPickupAddress when hasMaterial is false.
        var badQuoteOrder = await customer.Http.PostAsJsonAsync("/api/orders/quote", new PlaceOrderRequest(
            DesignId: null,
            MeasurementVersionId: versionId,
            DeliveryAddress: deliveryAddr,
            MaterialPickupAddress: deliveryAddr,
            Notes: null,
            DeliveryMethod: "Delivery",
            Express: false,
            AcceptCancellationTerms: true,
            CustomQuoteId: q1!.QuoteId));
        Assert.Equal(HttpStatusCode.BadRequest, badQuoteOrder.StatusCode);

        // T41: a tailor blacklisted after quoting can't take the order.
        var q2 = (await q2Resp.Content.ReadFromJsonAsync<CustomRequestQuoteResponse>())!;
        var tailor2Email = (await tailor2.Client.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        (await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Email", tailor2Email, "Fake identity documents found after quoting", "Case 88"))).EnsureSuccessStatusCode();
        var blockedOrder = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            DesignId: null, MeasurementVersionId: versionId, DeliveryAddress: deliveryAddr, MaterialPickupAddress: null, Notes: null,
            DeliveryMethod: "SelfPickup", Express: false, AcceptCancellationTerms: true, CustomQuoteId: q2.QuoteId));
        Assert.Equal(HttpStatusCode.Conflict, blockedOrder.StatusCode);

        var placeResp = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            DesignId: null,
            MeasurementVersionId: versionId,
            DeliveryAddress: deliveryAddr,
            MaterialPickupAddress: null,
            Notes: "Extra room in the sleeves please",
            DeliveryMethod: "SelfPickup",
            Express: false,
            AcceptCancellationTerms: true,
            CustomQuoteId: q1.QuoteId));
        Assert.Equal(HttpStatusCode.Created, placeResp.StatusCode);
        var order = await placeResp.Content.ReadFromJsonAsync<OrderDetailResponse>();
        Assert.NotNull(order);
        Assert.Equal("Accepted", order!.Status);
        Assert.False(order.RequiresMaterialPickup);
        Assert.Equal(95_000_00, order.PriceMinor);
        Assert.Equal(draft.RequestId, order.CustomRequestId);
        Assert.Equal(q1.QuoteId, order.CustomQuoteId);
        // The tailor sews from the customer's own photos.
        Assert.NotNull(Assert.Single(order.DesignPhotoUrls!));

        // Request is now Awarded and competing quote is Declined.
        var afterAward = await customer.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{draft.RequestId}");
        Assert.Equal("Awarded", afterAward!.Status);
        Assert.Equal(order.OrderId, afterAward.OrderId);
        Assert.Contains(afterAward.Quotes, q => q.QuoteId == q1.QuoteId && q.Status == "Selected");
        Assert.Contains(afterAward.Quotes, q => q.QuoteId != q1.QuoteId && q.Status == "Declined");

        // 6. Cancelling before paying brings the request and every quote back.
        (await customer.Http.PostAsJsonAsync($"/api/orders/{order.OrderId}/transitions", new OrderTransitionRequest("Cancelled", "Changed my mind", null)))
            .EnsureSuccessStatusCode();
        var reopened = (await customer.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{draft.RequestId}"))!;
        Assert.Equal("Open", reopened.Status);
        Assert.Null(reopened.OrderId);
        Assert.Equal(2, reopened.Quotes.Count(q => q.Status == "Submitted"));
    }

    [Fact]
    public async Task A_quote_shows_the_tailors_current_photo_and_a_request_nobody_can_take_stays_a_draft()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var requestId = await DraftWithPhotoAsync(customer, lat, lng);

        var nobody = await customer.Http.PostAsync($"/api/custom-requests/{requestId}/publish", null);
        Assert.Equal(HttpStatusCode.Conflict, nobody.StatusCode);
        Assert.Contains("saved as a draft", await nobody.Content.ReadAsStringAsync());
        Assert.Equal("Draft", (await customer.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{requestId}"))!.Status);

        // A tailor joins the area later: the same draft can be sent.
        var tailor = await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "New In Town");
        (await customer.Http.PostAsync($"/api/custom-requests/{requestId}/publish", null)).EnsureSuccessStatusCode();
        (await tailor.Client.Http.PutAsJsonAsync($"/api/custom-requests/{requestId}/quotes/me",
            new SubmitCustomQuoteRequest("Velvet and embroidery included.", 9, 90_000_00))).EnsureSuccessStatusCode();

        // The photo is added after the match was saved, so only a link made on reading can show it.
        var photo = await tailor.Client.Http.PostAsJsonAsync("/api/tailors/me/photos", new PhotoUploadRequest("image/jpeg"));
        photo.EnsureSuccessStatusCode();
        api.Storage.CompleteUpload((await photo.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.UploadUrl);
        var detail = (await customer.Http.GetFromJsonAsync<CustomRequestDetailResponse>($"/api/custom-requests/{requestId}"))!;
        Assert.NotNull(Assert.Single(detail.Quotes).TailorCoverPhotoUrl);
    }

    [Fact]
    public async Task Photos_whose_upload_link_expired_unused_are_left_out_but_one_must_have_arrived()
    {
        var (lat, lng) = NextOrigin();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await CreateTailorAsync(lat + 0.01, lng, verify: true, name: "Late Upload Tailor");

        var requestId = await DraftWithPhotoAsync(customer, lat, lng);
        await AddUnfinishedPhotoAsync(customer, requestId);
        await AgePhotosAsync(requestId);
        var published = await customer.Http.PostAsync($"/api/custom-requests/{requestId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Single((await published.Content.ReadFromJsonAsync<PublishCustomRequestResponse>())!.Request.Photos);

        var emptyId = await DraftAsync(customer, lat, lng);
        await AddUnfinishedPhotoAsync(customer, emptyId);
        await AgePhotosAsync(emptyId);
        var refused = await customer.Http.PostAsync($"/api/custom-requests/{emptyId}/publish", null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("never finished uploading", await refused.Content.ReadAsStringAsync());
    }

    private static async Task<string> AddUnfinishedPhotoAsync(TestUserClient customer, string requestId)
    {
        var photo = await customer.Http.PostAsJsonAsync($"/api/custom-requests/{requestId}/photos", new CustomRequestPhotoUploadRequest("image/jpeg"));
        photo.EnsureSuccessStatusCode();
        return (await photo.Content.ReadFromJsonAsync<CustomRequestPhotoUploadResponse>())!.UploadUrl;
    }

    private async Task AgePhotosAsync(string requestId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
        await db.Set<CustomRequestPhoto>()
            .Where(p => EF.Property<string>(p, "CustomRequestId") == requestId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.CreatedAtUtc, DateTimeOffset.UtcNow.AddMinutes(-16)));
    }

    private async Task<string> DraftWithPhotoAsync(TestUserClient customer, double lat, double lng)
    {
        var requestId = await DraftAsync(customer, lat, lng);
        api.Storage.CompleteUpload(await AddUnfinishedPhotoAsync(customer, requestId));
        return requestId;
    }

    private static async Task<string> DraftAsync(TestUserClient customer, double lat, double lng)
    {
        var created = await customer.Http.PostAsJsonAsync("/api/custom-requests", new CreateCustomRequestRequest(
            "Royal Velvet Agbada", "Navy velvet agbada with subtle gold embroidery.", "Agbada", HasMaterial: false,
            NeededBy: null, Latitude: lat, Longitude: lng, City: "Lagos", CountryCode: "NG"));
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync<CustomRequestDetailResponse>())!.RequestId;
    }

    private sealed record TailorFixture(TestUserClient Client, string TailorId);

    private async Task<TailorFixture> CreateTailorAsync(double lat, double lng, bool verify, string name)
    {
        var client = await api.CreateClientAsync(TestRoles.Tailor);
        var saveResp = await client.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            name,
            "Bespoke studio",
            new TailorAddressDto("99 Secret Workshop Rd", "Lagos", "Lagos", "NG", null),
            lat, lng, "Standard", 7));
        Assert.Equal(HttpStatusCode.OK, saveResp.StatusCode);
        var profile = await saveResp.Content.ReadFromJsonAsync<TailorProfileResponse>();
        var tailorId = profile!.TailorId;

        if (verify)
        {
            foreach (var docType in new[] { "GovernmentId", "Portfolio" })
            {
                var docResp = await client.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents",
                    new KycUploadRequest(docType, "application/pdf"));
                Assert.Equal(HttpStatusCode.Created, docResp.StatusCode);
                var doc = (await docResp.Content.ReadFromJsonAsync<KycUploadResponse>())!;
                api.Storage.CompleteUpload(doc.UploadUrl);
            }
            var submitResp = await client.Http.PostAsync("/api/tailors/me/kyc/submit", null);
            Assert.Equal(HttpStatusCode.OK, submitResp.StatusCode);

            var admin = await api.CreateClientAsync(TestRoles.Admin);
            var verifyResp = await admin.Http.PostAsync($"/api/admin/tailors/{tailorId}/verify", null);
            Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);

            // Publish an Agbada design so category="Agbada" matches this verified tailor.
            var designResp = await client.Http.PostAsJsonAsync("/api/tailors/me/designs",
                new SaveDesignRequest("Classic Agbada", "Handcrafted agbada", "Agbada", 80_000_00, 7, true));
            designResp.EnsureSuccessStatusCode();
            var design = (await designResp.Content.ReadFromJsonAsync<DesignResponse>())!;
            var dPhotoResp = await client.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos",
                new PhotoUploadRequest("image/jpeg"));
            dPhotoResp.EnsureSuccessStatusCode();
            var dPhoto = (await dPhotoResp.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
            api.Storage.CompleteUpload(dPhoto.UploadUrl);
            (await client.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/publish", null)).EnsureSuccessStatusCode();
        }

        return new TailorFixture(client, tailorId);
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}
