using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Customers review delivered orders, everyone sees the published reviews, and admins moderate them.</summary>
[Collection(IntegrationCollection.Name)]
public class ReviewTests(TailorFitApiFactory api)
{
    private static readonly CreateOrUpdateReviewRequest FiveStars = new(5, "Excellent", "Lovely finish.");

    [Fact]
    public async Task Only_the_orders_own_customer_can_review_it_and_others_cant_tell_it_exists()
    {
        var (_, design) = await PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var stranger = await api.CreateClientAsync(TestRoles.Customer);
        var orderId = await PlaceOrderAsync(customer, design.DesignId);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(customer, orderId, FiveStars)).StatusCode);
        await DeliverAsync(orderId);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(customer, orderId, FiveStars)).StatusCode);

        var path = $"/api/orders/{orderId}/review";
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SubmitAsync(stranger, orderId, FiveStars)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AddPhotoAsync(stranger, orderId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.DeleteAsync($"{path}/photos/RPH-1")).StatusCode);

        var own = await customer.Http.GetFromJsonAsync<DesignReviewResponse>(path);
        Assert.Equal(orderId, own!.OrderId);
        var seen = Assert.Single((await ListAsync(stranger, design.DesignId)).Items);
        Assert.Equal(own.ReviewId, seen.ReviewId);
        Assert.Null(seen.OrderId);
    }

    [Fact]
    public async Task Reviews_sent_at_the_same_time_leave_one_review_with_at_most_four_photos()
    {
        var (_, design) = await PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var orderId = await PlaceOrderAsync(customer, design.DesignId);
        await DeliverAsync(orderId);

        var submits = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SubmitAsync(customer, orderId, FiveStars)));
        Assert.Contains(submits, r => r.StatusCode == HttpStatusCode.OK);
        Assert.All(submits, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.Equal(1, (await ListAsync(customer, design.DesignId)).ReviewCount);

        var photos = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => AddPhotoAsync(customer, orderId)));
        Assert.All(photos, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var saved = await customer.Http.GetFromJsonAsync<DesignReviewResponse>($"/api/orders/{orderId}/review");
        Assert.Equal(photos.Count(r => r.StatusCode == HttpStatusCode.Created), saved!.Photos.Count);
        Assert.InRange(saved.Photos.Count, 1, DesignReview.MaxPhotos);
    }

    [Fact]
    public async Task Hiding_a_review_takes_it_off_the_design_and_out_of_the_rating()
    {
        var (_, design) = await PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var orderId = await PlaceOrderAsync(customer, design.DesignId);
        await DeliverAsync(orderId);
        var review = (await (await SubmitAsync(customer, orderId, FiveStars)).Content.ReadFromJsonAsync<DesignReviewResponse>())!;
        Assert.Equal(1, (await DesignAsync(customer, design.DesignId)).RatingCount);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var moderate = $"/api/admin/reviews/{review.ReviewId}/moderate";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(moderate, new ModerateReviewRequest("7"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/reviews?status=7")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/reviews?condition=7")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsJsonAsync(moderate, new ModerateReviewRequest("Hidden", "Off topic"))).StatusCode);
        Assert.Empty((await ListAsync(customer, design.DesignId)).Items);
        Assert.Equal(0, (await DesignAsync(customer, design.DesignId)).RatingCount);
        var hidden = await admin.Http.GetFromJsonAsync<PagedResponse<AdminReviewResponse>>(
            $"/api/admin/reviews?status=hidden&designId={design.DesignId}");
        Assert.Equal(orderId, Assert.Single(hidden!.Items).OrderId);
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_reviews_from_the_designs_rating()
    {
        var (_, design) = await PublishedDesignAsync(api, 20_000_00);
        var leaving = await ReviewedAsync(design.DesignId, FiveStars);
        var staying = await ReviewedAsync(design.DesignId, new(3, "Fair"));
        Assert.Equal(4, (await DesignAsync(staying, design.DesignId)).AverageRating);

        var requested = await leaving.Http.PostAsJsonAsync("/api/users/me/deletion",
            new RequestAccountDeletionRequest(TailorFitApiFactory.UserPassword, "DELETE"));
        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        await using (var scope = api.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<AccountDeletionSweep>().RunAsync(DateTimeOffset.UtcNow.AddDays(15));

        var after = await DesignAsync(staying, design.DesignId);
        Assert.Equal(1, after.RatingCount);
        Assert.Equal(3, after.AverageRating);
    }

    private async Task<TestUserClient> ReviewedAsync(string designId, CreateOrUpdateReviewRequest review)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var orderId = await PlaceOrderAsync(customer, designId);
        await DeliverAsync(orderId, OrderStatus.Completed);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(customer, orderId, review)).StatusCode);
        return customer;
    }

    private static Task<HttpResponseMessage> SubmitAsync(TestUserClient who, string orderId, CreateOrUpdateReviewRequest review) =>
        who.Http.PutAsJsonAsync($"/api/orders/{orderId}/review", review);

    private static Task<HttpResponseMessage> AddPhotoAsync(TestUserClient who, string orderId) =>
        who.Http.PostAsJsonAsync($"/api/orders/{orderId}/review/photos", new ReviewPhotoUploadRequest("image/jpeg"));

    private static async Task<DesignReviewsPageResponse> ListAsync(TestUserClient who, string designId) =>
        (await who.Http.GetFromJsonAsync<DesignReviewsPageResponse>($"/api/designs/{designId}/reviews"))!;

    private static async Task<DesignDetail> DesignAsync(TestUserClient who, string designId) =>
        (await who.Http.GetFromJsonAsync<DesignDetail>($"/api/designs/{designId}"))!;

    private static async Task<string> PlaceOrderAsync(TestUserClient customer, string designId)
    {
        var address = new OrderAddressDto("12 Admiralty Way", "Lekki", null, "NG", null, "+2348012345678", null, 6.4474, 3.4720);
        var response = await customer.Http.PostAsJsonAsync("/api/orders",
            new PlaceOrderRequest(designId, await MeasurementVersionAsync(customer), address, address, null, AcceptCancellationTerms: true));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
    }

    /// <summary>Jumps straight to the status: how an order gets there is covered by the order and handover tests.</summary>
    private async Task DeliverAsync(string orderId, OrderStatus status = OrderStatus.Delivered)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TailorFitDbContext>().Set<Order>().Where(o => o.Id == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, status));
    }
}
