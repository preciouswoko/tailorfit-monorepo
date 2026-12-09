using System.Net;
using System.Net.Http.Json;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Handovers as the apps do them (T21): the code holder reads their code from the order's tracking and the rider
/// sends it, optionally with a photo of the goods.
/// </summary>
internal static class TestHandovers
{
    /// <summary>The rider's active trip on this order.</summary>
    public static async Task<RiderTripResponse> ActiveTripAsync(TestUserClient rider, string orderId)
    {
        var trips = await rider.Http.GetFromJsonAsync<PagedResponse<RiderTripResponse>>("/api/riders/me/trips?group=active");
        return Assert.Single(trips!.Items, t => t.OrderId == orderId);
    }

    /// <summary>The code <paramref name="holder"/> (the order's customer or tailor) sees for a trip.</summary>
    public static async Task<string?> CodeAsync(TestUserClient holder, string orderId, string tripId)
    {
        var tracking = await holder.Http.GetFromJsonAsync<OrderTrackingResponse>($"/api/orders/{orderId}/tracking");
        return Assert.Single(tracking!.Trips, t => t.TripId == tripId).HandoverCode;
    }

    /// <summary>Uploads a handover photo and returns its key.</summary>
    public static async Task<string> PhotoAsync(TailorFitApiFactory api, TestUserClient rider, string tripId, string stage)
    {
        var response = await rider.Http.PostAsJsonAsync($"/api/riders/me/trips/{tripId}/handovers/{stage}/photo", new HandoverPhotoUploadRequest("image/jpeg"));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var upload = (await response.Content.ReadFromJsonAsync<HandoverPhotoUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
        return upload.PhotoKey;
    }

    public static Task<HttpResponseMessage> SendAsync(TestUserClient rider, string tripId, string stage, string? code, string? photoKey = null) =>
        rider.Http.PostAsJsonAsync($"/api/riders/me/trips/{tripId}/handovers/{stage}", new ConfirmHandoverRequest(code, photoKey, 6.5, 3.4));

    /// <summary>A correct handover with the holder's code, and a photo of the goods when <paramref name="withPhoto"/>.</summary>
    public static async Task<RiderTripResponse> HandOverAsync(
        TailorFitApiFactory api, TestUserClient rider, TestUserClient holder, string orderId, string stage, bool withPhoto = false)
    {
        var trip = await ActiveTripAsync(rider, orderId);
        var code = await CodeAsync(holder, orderId, trip.TripId);
        var photo = withPhoto ? await PhotoAsync(api, rider, trip.TripId, stage) : null;
        var response = await SendAsync(rider, trip.TripId, stage, code, photo);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{stage}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<RiderTripResponse>())!;
    }
}
