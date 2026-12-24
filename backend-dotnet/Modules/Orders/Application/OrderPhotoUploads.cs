using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>A photo that may be kept with an order. Key is null only where photo storage isn't set up, so none can be asked for.</summary>
public sealed record CheckedPhoto(string? Key);

/// <summary>
/// The tailor's proof photos: the finished garment when they mark it ready, and the customer's fabric when it goes home
/// after a cancellation. Uploaded straight to private storage, then named in the request they prove.
/// </summary>
public sealed class OrderPhotoUploads(IOrderRepository orders, IObjectStorage storage)
{
    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["image/heic"] = "heic"
    };

    public async Task<Result<OrderPhotoUploadResponse>> RequestAsync(
        string tailorUserId, string orderId, OrderPhotoUploadRequest request, CancellationToken ct = default)
    {
        var kind = Enum.GetValues<OrderPhotoKind>()
            .Select(k => (OrderPhotoKind?)k)
            .FirstOrDefault(k => string.Equals(k.ToString(), request.Kind?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (kind is null) return Error.Validation($"kind must be one of {string.Join(", ", Enum.GetNames<OrderPhotoKind>())}.");
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedContentTypes.TryGetValue(contentType, out var extension))
            return Error.Validation($"contentType must be one of {string.Join(", ", AllowedContentTypes.Keys)}.");

        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.TailorUserId != tailorUserId) return Error.NotFound();
        var isDue = kind == OrderPhotoKind.Ready
            ? order.Status == OrderStatus.FittingQC
            : order.FabricReturn is { IsWaiting: true };
        if (!isDue) return Error.Conflict("This order isn't waiting for that photo.");
        if (!storage.IsConfigured) return Error.Unavailable("Photo storage is not configured.");

        var key = $"{order.PhotoFolder(kind.Value)}{Guid.NewGuid():N}.{extension}";
        return new OrderPhotoUploadResponse(key, storage.CreatePresignedPutUrl(key, contentType));
    }

    /// <summary>
    /// The photo the tailor must send to mark the garment ready. Orders this isn't about (someone else's, or not at that
    /// step) pass: the state machine answers for those.
    /// </summary>
    public async Task<Result<CheckedPhoto>> CheckReadyAsync(string orderId, string tailorUserId, string? photoKey, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.TailorUserId != tailorUserId || order.Status != OrderStatus.FittingQC || !storage.IsConfigured)
            return new CheckedPhoto(null);
        return await CheckAsync(order, OrderPhotoKind.Ready, photoKey,
            "Take a photo of the finished garment to mark it ready (photoKey). Update your app if you can't add one.", ct);
    }

    internal async Task<Result<CheckedPhoto>> CheckAsync(
        Order order, OrderPhotoKind kind, string? photoKey, string whenMissing, CancellationToken ct)
    {
        var key = photoKey?.Trim();
        if (string.IsNullOrEmpty(key)) return Error.Validation(whenMissing);
        if (!storage.IsConfigured) return Error.Unavailable("Photo storage is not configured.");
        if (!key.StartsWith(order.PhotoFolder(kind), StringComparison.Ordinal) || !await storage.ExistsAsync(key, ct))
            return Error.Validation("That photo wasn't uploaded for this order. Take it again.");
        return new CheckedPhoto(key);
    }
}
