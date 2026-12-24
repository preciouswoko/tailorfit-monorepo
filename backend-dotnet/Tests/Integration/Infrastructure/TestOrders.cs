using System.Net;
using System.Net.Http.Json;
using TailorFit.Modules.Orders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Order steps that need a photo, done as the tailor's app does them.</summary>
internal static class TestOrders
{
    /// <summary>Uploads one of the tailor's photos (Ready or FabricReturn) and returns its key.</summary>
    public static async Task<string> PhotoAsync(TailorFitApiFactory api, TestUserClient tailor, string orderId, string kind)
    {
        var response = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/photos", new OrderPhotoUploadRequest(kind, "image/jpeg"));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var upload = (await response.Content.ReadFromJsonAsync<OrderPhotoUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
        return upload.PhotoKey;
    }

    /// <summary>FittingQC to ReadyForPickup, with a photo of the finished garment.</summary>
    public static async Task<OrderTimelineResponse> MarkReadyAsync(TailorFitApiFactory api, TestUserClient tailor, string orderId)
    {
        var photo = await PhotoAsync(api, tailor, orderId, "Ready");
        var response = await tailor.Http.PostAsJsonAsync(
            $"/api/orders/{orderId}/transitions", new OrderTransitionRequest("ReadyForPickup", null, null, PhotoKey: photo));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderTimelineResponse>())!;
    }

    /// <summary>The tailor photographs the customer's fabric before a rider takes it home.</summary>
    public static async Task AddFabricPhotoAsync(TailorFitApiFactory api, TestUserClient tailor, string orderId)
    {
        var photo = await PhotoAsync(api, tailor, orderId, "FabricReturn");
        var response = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/fabric-return/photo", new FabricReturnPhotoRequest(photo));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }
}
