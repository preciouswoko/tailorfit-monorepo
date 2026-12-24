using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Orders.Application;

public interface IDesignReviewRepository
{
    Task<DesignReview?> FindByIdAsync(string reviewId, CancellationToken ct = default);
    Task<DesignReview?> FindByOrderAsync(string orderId, CancellationToken ct = default);
    Task<(IReadOnlyList<DesignReview> Items, int Total, int PublishedCount, int PublishedTotalStars)> ListPublishedForDesignAsync(
        string designId, PageRequest page, CancellationToken ct = default);
    Task<(int Count, int TotalStars)> GetPublishedAggregateForDesignAsync(string designId, CancellationToken ct = default);
    Task<(IReadOnlyList<(DesignReview Review, string OrderTitle)> Items, int Total)> SearchAdminAsync(
        ReviewStatus? status,
        ReviewCondition? condition,
        int? maxRating,
        string? designId,
        string? search,
        IReadOnlyCollection<string>? matchingCustomerIds,
        PageRequest page,
        CancellationToken ct = default);
    void Add(DesignReview review);
    void Remove(DesignReview review);

    /// <summary>Saves, or returns false when another request changed or created the same review first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Reads enum values by name only, so a number like "7" is refused.</summary>
internal static class WireEnum
{
    public static bool TryParse<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out result);
    }
}

internal static class ReviewMessages
{
    public const string ChangedConcurrently = "This review was changed by another request. Reload and try again.";
}

internal static class ReviewMapper
{
    private const int PhotoLinkMinutes = 60;

    /// <summary>For the customer who wrote the review.</summary>
    public static DesignReviewResponse ToOwn(DesignReview review, string displayName, IObjectStorage? storage) =>
        ToPublic(review, displayName, storage) with { OrderId = review.OrderId };

    /// <summary>For everyone who opens the design: no order id, because that order is between its customer and tailor.</summary>
    public static DesignReviewResponse ToPublic(
        DesignReview review, string displayName, IObjectStorage? storage) => new(
        review.Id,
        null,
        review.DesignId,
        review.TailorId,
        displayName,
        review.Rating,
        review.Condition.ToString(),
        review.Comment,
        review.Status.ToString(),
        ToPhotos(review, storage),
        review.CreatedAtUtc,
        review.UpdatedAtUtc);

    public static AdminReviewResponse ToAdmin(
        DesignReview review, string orderTitle, UserContact? customer, IObjectStorage? storage) => new(
        review.Id,
        review.OrderId,
        orderTitle,
        review.DesignId,
        review.TailorId,
        review.CustomerUserId,
        customer?.FullName ?? "Customer",
        customer?.Email,
        review.Rating,
        review.Condition.ToString(),
        review.Comment,
        review.Status.ToString(),
        review.AdminModerationNote,
        review.ModeratedByUserId,
        review.ModeratedAtUtc,
        ToPhotos(review, storage),
        review.CreatedAtUtc,
        review.UpdatedAtUtc);

    public static string ShortCustomerName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "TailorFit Customer";
        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return parts[0];
        return $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }

    private static IReadOnlyList<ReviewPhotoResponse> ToPhotos(DesignReview review, IObjectStorage? storage) =>
        review.Photos
            .OrderBy(p => p.CreatedAtUtc)
            .Select(p => new ReviewPhotoResponse(
                p.Id,
                storage is { IsConfigured: true } ? storage.CreatePresignedGetUrl(p.ObjectKey, PhotoLinkMinutes) : null,
                p.CreatedAtUtc))
            .ToList();
}

/// <summary>Customer submits or updates their verified review on a Delivered or Completed order.</summary>
public sealed class SubmitOrderReview(
    IOrderRepository orders,
    IDesignReviewRepository reviews,
    IDesignCatalogue catalogue,
    IUserDirectory users,
    IObjectStorage storage,
    TimeProvider clock)
{
    public async Task<Result<DesignReviewResponse>> HandleAsync(
        string customerUserId, string orderId, CreateOrUpdateReviewRequest request, CancellationToken ct = default)
    {
        var (condition, validationError) = DesignReview.Validate(request.Rating, request.Condition, request.Comment);
        if (validationError is not null) return Error.Validation(validationError);

        var order = await orders.FindAsync(orderId, ct);
        if (order is null || !string.Equals(order.CustomerUserId, customerUserId, StringComparison.Ordinal))
            return Error.NotFound("Order not found.");
        if (order.Status is not (OrderStatus.Delivered or OrderStatus.Completed))
            return Error.Conflict("You can review an order after it has been delivered or completed.");

        var now = clock.GetUtcNow();
        var review = await reviews.FindByOrderAsync(order.Id, ct);
        if (review is null)
        {
            review = DesignReview.Create(
                order.Id, order.DesignId, order.TailorId, customerUserId, request.Rating, condition!.Value, request.Comment, now);
            reviews.Add(review);
        }
        else
        {
            review.Update(request.Rating, condition!.Value, request.Comment, now);
        }

        if (!await reviews.TrySaveChangesAsync(ct)) return Error.Conflict(ReviewMessages.ChangedConcurrently);

        if (!string.IsNullOrWhiteSpace(review.DesignId))
        {
            var (count, totalStars) = await reviews.GetPublishedAggregateForDesignAsync(review.DesignId, ct);
            await catalogue.SetRatingAggregateAsync(review.DesignId, count, totalStars, ct);
        }

        var contact = await users.GetContactAsync(customerUserId, ct);
        return ReviewMapper.ToOwn(review, ReviewMapper.ShortCustomerName(contact?.FullName), storage);
    }
}

/// <summary>Reads the signed-in customer's review for one of their orders.</summary>
public sealed class GetMyOrderReview(
    IOrderRepository orders,
    IDesignReviewRepository reviews,
    IUserDirectory users,
    IObjectStorage storage)
{
    public async Task<Result<DesignReviewResponse>> HandleAsync(
        string customerUserId, string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || !string.Equals(order.CustomerUserId, customerUserId, StringComparison.Ordinal))
            return Error.NotFound("Order not found.");

        var review = await reviews.FindByOrderAsync(order.Id, ct);
        if (review is null) return Error.NotFound("No review submitted for this order yet.");

        var contact = await users.GetContactAsync(customerUserId, ct);
        return ReviewMapper.ToOwn(review, ReviewMapper.ShortCustomerName(contact?.FullName), storage);
    }
}

/// <summary>Uploads or deletes photos of the received garment on a customer's order review.</summary>
public sealed class ManageReviewPhotos(
    IOrderRepository orders,
    IDesignReviewRepository reviews,
    IObjectStorage storage,
    TimeProvider clock)
{
    private const int UploadUrlMinutes = 15;

    public async Task<Result<ReviewPhotoUploadResponse>> RequestUploadAsync(
        string customerUserId, string orderId, ReviewPhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!DesignReview.AllowedPhotoContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", DesignReview.AllowedPhotoContentTypes.Keys)}.");

        var order = await orders.FindAsync(orderId, ct);
        if (order is null || !string.Equals(order.CustomerUserId, customerUserId, StringComparison.Ordinal))
            return Error.NotFound("Order not found.");

        var review = await reviews.FindByOrderAsync(order.Id, ct);
        if (review is null) return Error.NotFound("Submit your review rating first before uploading photos.");
        if (!review.CanAddPhoto)
            return Error.Conflict($"A review holds at most {DesignReview.MaxPhotos} photos.");
        if (!storage.IsConfigured)
            return Error.Unavailable("Photo storage is not configured.");

        var photo = review.AddPhoto(contentType, clock.GetUtcNow());
        if (!await reviews.TrySaveChangesAsync(ct)) return Error.Conflict(ReviewMessages.ChangedConcurrently);

        var uploadUrl = storage.CreatePresignedPutUrl(photo.ObjectKey, contentType, UploadUrlMinutes);
        return new ReviewPhotoUploadResponse(photo.Id, photo.ObjectKey, uploadUrl, UploadUrlMinutes * 60);
    }

    public async Task<Result<bool>> DeletePhotoAsync(
        string customerUserId, string orderId, string photoId, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || !string.Equals(order.CustomerUserId, customerUserId, StringComparison.Ordinal))
            return Error.NotFound("Order not found.");

        var review = await reviews.FindByOrderAsync(order.Id, ct);
        if (review is null) return Error.NotFound("Review not found.");

        var removed = review.RemovePhoto(photoId, clock.GetUtcNow());
        if (removed is null) return Error.NotFound("Photo not found.");

        // The file goes first: if storage fails, the record stays and the customer can try again.
        if (storage.IsConfigured) await storage.DeleteObjectsAsync([removed.ObjectKey], ct);
        if (!await reviews.TrySaveChangesAsync(ct)) return Error.Conflict(ReviewMessages.ChangedConcurrently);
        return true;
    }
}

/// <summary>Publicly readable published reviews for a catalogue design.</summary>
public sealed class ListDesignReviews(
    IDesignReviewRepository reviews,
    IUserDirectory users,
    IObjectStorage storage)
{
    public async Task<Result<DesignReviewsPageResponse>> HandleAsync(
        string designId, PageRequest page, CancellationToken ct = default)
    {
        var (items, total, pubCount, pubTotalStars) = await reviews.ListPublishedForDesignAsync(designId, page, ct);
        var customerIds = items.Select(r => r.CustomerUserId).Distinct().ToList();
        var contacts = customerIds.Count == 0
            ? new Dictionary<string, UserContact>()
            : (await users.GetContactsAsync(customerIds, ct)).ToDictionary(c => c.UserId);

        double? average = pubCount == 0 ? null : Math.Round((double)pubTotalStars / pubCount, 2);
        var mapped = items.Select(r =>
        {
            contacts.TryGetValue(r.CustomerUserId, out var c);
            return ReviewMapper.ToPublic(r, ReviewMapper.ShortCustomerName(c?.FullName), storage);
        }).ToList();

        return new DesignReviewsPageResponse(average, pubCount, mapped, page.Page, page.PageSize, total);
    }
}

/// <summary>Admin moderation queue for all customer reviews, with filtering by status, condition, rating, and search.</summary>
public sealed class ListAdminReviews(
    IDesignReviewRepository reviews,
    IUserDirectory users,
    IObjectStorage storage)
{
    public async Task<Result<PagedResponse<AdminReviewResponse>>> HandleAsync(
        string? status,
        string? condition,
        int? maxRating,
        string? designId,
        string? search,
        PageRequest page,
        CancellationToken ct = default)
    {
        ReviewStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            if (!WireEnum.TryParse<ReviewStatus>(status, out var s))
                return Error.Validation("status must be Published, Hidden, or All.");
            parsedStatus = s;
        }

        ReviewCondition? parsedCondition = null;
        if (!string.IsNullOrWhiteSpace(condition) && !condition.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            if (!WireEnum.TryParse<ReviewCondition>(condition, out var c))
                return Error.Validation("condition must be Excellent, Good, Fair, Poor, or All.");
            parsedCondition = c;
        }

        IReadOnlyCollection<string>? matchedUsers = null;
        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (trimmedSearch is not null)
            matchedUsers = await users.SearchUserIdsAsync(trimmedSearch, 100, ct);

        var (items, total) = await reviews.SearchAdminAsync(
            parsedStatus, parsedCondition, maxRating,
            string.IsNullOrWhiteSpace(designId) ? null : designId.Trim(),
            trimmedSearch, matchedUsers, page, ct);

        var userIds = items.Select(x => x.Review.CustomerUserId).Distinct().ToList();
        var contacts = userIds.Count == 0
            ? new Dictionary<string, UserContact>()
            : (await users.GetContactsAsync(userIds, ct)).ToDictionary(c => c.UserId);

        var mapped = items.Select(x =>
        {
            contacts.TryGetValue(x.Review.CustomerUserId, out var c);
            return ReviewMapper.ToAdmin(x.Review, x.OrderTitle, c, storage);
        }).ToList();

        return new PagedResponse<AdminReviewResponse>(mapped, page.Page, page.PageSize, total);
    }
}

/// <summary>Admin publishes or hides a customer review, recalculating the design's public rating average.</summary>
public sealed class ModerateAdminReview(
    IDesignReviewRepository reviews,
    IOrderRepository orders,
    IDesignCatalogue catalogue,
    IUserDirectory users,
    IObjectStorage storage,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminReviewResponse>> HandleAsync(
        string adminUserId, string reviewId, ModerateReviewRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<ReviewStatus>(request.Status, out var nextStatus))
            return Error.Validation("status must be Published or Hidden.");

        var review = await reviews.FindByIdAsync(reviewId, ct);
        if (review is null) return Error.NotFound("Review not found.");

        var err = review.Moderate(nextStatus, request.ModerationNote, adminUserId, clock.GetUtcNow());
        if (err is not null) return Error.Validation(err);

        if (!await reviews.TrySaveChangesAsync(ct)) return Error.Conflict(ReviewMessages.ChangedConcurrently);

        if (!string.IsNullOrWhiteSpace(review.DesignId))
        {
            var (count, totalStars) = await reviews.GetPublishedAggregateForDesignAsync(review.DesignId, ct);
            await catalogue.SetRatingAggregateAsync(review.DesignId, count, totalStars, ct);
        }

        var detail = string.IsNullOrWhiteSpace(review.AdminModerationNote)
            ? $"Set review status to {nextStatus}"
            : $"Set review status to {nextStatus}: {review.AdminModerationNote}";
        await audit.RecordAsync(adminUserId, AuditActions.ReviewModerated, AuditSubjectTypes.DesignReview, review.Id, detail, ct);

        var order = await orders.FindAsync(review.OrderId, ct);
        var contact = await users.GetContactAsync(review.CustomerUserId, ct);
        return ReviewMapper.ToAdmin(review, order?.Title ?? review.OrderId, contact, storage);
    }
}

/// <summary>Admin permanently deletes a review and its uploaded photos, recalculating the design rating average.</summary>
public sealed class DeleteAdminReview(
    IDesignReviewRepository reviews,
    IDesignCatalogue catalogue,
    IObjectStorage storage,
    IAuditLog audit)
{
    public async Task<Result<bool>> HandleAsync(string adminUserId, string reviewId, CancellationToken ct = default)
    {
        var review = await reviews.FindByIdAsync(reviewId, ct);
        if (review is null) return Error.NotFound("Review not found.");

        var designId = review.DesignId;
        var photoKeys = review.Photos.Select(p => p.ObjectKey).ToList();

        // The files go first: if storage fails, the review stays and the admin can try again.
        if (photoKeys.Count > 0 && storage.IsConfigured) await storage.DeleteObjectsAsync(photoKeys, ct);

        reviews.Remove(review);
        if (!await reviews.TrySaveChangesAsync(ct)) return Error.Conflict(ReviewMessages.ChangedConcurrently);

        if (!string.IsNullOrWhiteSpace(designId))
        {
            var (count, totalStars) = await reviews.GetPublishedAggregateForDesignAsync(designId, ct);
            await catalogue.SetRatingAggregateAsync(designId, count, totalStars, ct);
        }

        await audit.RecordAsync(adminUserId, AuditActions.ReviewDeleted, AuditSubjectTypes.DesignReview, reviewId,
            $"Deleted review for order {review.OrderId}", ct);
        return true;
    }
}
