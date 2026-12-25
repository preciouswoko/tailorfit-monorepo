using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Orders.Application;

public interface ICustomRequestRepository
{
    /// <summary>Loads a custom request with photos, matches, and quotes, tracked for updates.</summary>
    Task<CustomRequest?> FindAsync(string requestId, CancellationToken ct = default);

    /// <summary>Loads the custom request containing the given quote id, tracked for updates.</summary>
    Task<CustomRequest?> FindByQuoteIdAsync(string quoteId, CancellationToken ct = default);

    void Add(CustomRequest request);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface ICustomRequestQueries
{
    Task<(IReadOnlyList<CustomRequest> Items, int Total)> ListForCustomerAsync(
        string customerUserId, CustomRequestStatus? status, DateTimeOffset now, PageRequest page, CancellationToken ct = default);

    Task<(IReadOnlyList<CustomRequest> Items, int Total)> ListBoardForTailorAsync(
        string tailorId, bool? hasMaterial, string? category, bool quotedOnly, DateTimeOffset now, PageRequest page, CancellationToken ct = default);
}

public sealed class CustomRequestMapper(IObjectStorage storage, DesignSpecs designSpecs, ITailorDirectory tailors)
{
    public string? PhotoUrl(CustomRequestPhoto photo) =>
        storage.IsConfigured ? storage.CreatePresignedGetUrl(photo.ObjectKey) : null;

    public CustomRequestPhotoResponse ToPhoto(CustomRequestPhoto photo) =>
        new(photo.Id, PhotoUrl(photo), photo.CreatedAtUtc);

    public async Task<CustomRequestQuoteResponse> ToQuoteAsync(CustomRequest request, CustomRequestQuote quote, CancellationToken ct = default) =>
        ToQuote(request, quote, await tailors.GetCoverPhotoUrlsAsync([quote.TailorId], ct));

    private static CustomRequestQuoteResponse ToQuote(
        CustomRequest request, CustomRequestQuote quote, IReadOnlyDictionary<string, string> covers)
    {
        var match = request.FindMatchForTailor(quote.TailorId);
        return new CustomRequestQuoteResponse(
            quote.Id,
            request.Id,
            quote.TailorId,
            match?.BusinessName ?? "Verified Tailor",
            match?.City ?? request.City,
            covers.GetValueOrDefault(quote.TailorId),
            match?.AverageRating,
            match?.RatingCount ?? 0,
            match?.CompletedOrders ?? 0,
            match?.DistanceKm,
            quote.PriceMinor,
            quote.Currency,
            quote.TurnaroundDays,
            quote.Description,
            quote.Status.ToString(),
            quote.CreatedAtUtc,
            quote.UpdatedAtUtc);
    }

    public CustomRequestSummaryResponse ToSummary(CustomRequest request, DateTimeOffset now)
    {
        var cover = request.Photos.OrderBy(p => p.CreatedAtUtc).FirstOrDefault();
        var activeQuoteCount = request.Quotes.Count(q => q.Status is CustomQuoteStatus.Submitted or CustomQuoteStatus.Selected);
        return new CustomRequestSummaryResponse(
            request.Id,
            request.Title,
            request.Category,
            request.HasMaterial,
            request.City,
            request.CountryCode,
            request.NeededBy,
            request.EffectiveStatus(now).ToString(),
            cover is null ? designSpecs.CoverUrl(request.DesignSpec) : PhotoUrl(cover),
            activeQuoteCount,
            request.Matches.Count,
            request.SelectedQuoteId,
            request.OrderId,
            request.ExpiresAtUtc,
            request.CreatedAtUtc,
            request.UpdatedAtUtc);
    }

    public async Task<CustomRequestDetailResponse> ToDetailAsync(
        CustomRequest request, string? viewerTailorId, DateTimeOffset now, CancellationToken ct = default)
    {
        var covers = await tailors.GetCoverPhotoUrlsAsync(request.Quotes.Select(q => q.TailorId).ToList(), ct);
        var visibleQuotes = viewerTailorId is null
            ? request.Quotes
                .Where(q => q.Status != CustomQuoteStatus.Withdrawn)
                .OrderBy(q => q.Status == CustomQuoteStatus.Selected ? 0 : 1)
                .ThenBy(q => q.PriceMinor)
                .ThenBy(q => q.TurnaroundDays)
                .Select(q => ToQuote(request, q, covers))
                .ToList()
            : request.Quotes
                .Where(q => string.Equals(q.TailorId, viewerTailorId, StringComparison.Ordinal) && q.Status != CustomQuoteStatus.Withdrawn)
                .Select(q => ToQuote(request, q, covers))
                .ToList();

        var match = viewerTailorId is null ? null : request.FindMatchForTailor(viewerTailorId);
        return new CustomRequestDetailResponse(
            request.Id,
            request.Title,
            request.Description,
            request.Category,
            request.HasMaterial,
            request.City,
            request.CountryCode,
            request.NeededBy,
            request.EffectiveStatus(now).ToString(),
            request.Matches.Count,
            request.SelectedQuoteId,
            request.OrderId,
            match?.DistanceKm,
            request.Photos.OrderBy(p => p.CreatedAtUtc).Select(ToPhoto).ToList(),
            visibleQuotes,
            request.ExpiresAtUtc,
            request.PublishedAtUtc,
            request.CreatedAtUtc,
            request.UpdatedAtUtc,
            designSpecs.ToResponse(request.DesignSpec));
    }

    public async Task<IReadOnlyList<TailorCustomRequestItemResponse>> ToBoardAsync(
        IReadOnlyList<CustomRequest> requests, string tailorId, DateTimeOffset now, CancellationToken ct = default)
    {
        var covers = await tailors.GetCoverPhotoUrlsAsync([tailorId], ct);
        return requests.Select(r => ToBoardItem(r, tailorId, covers, now)).ToList();
    }

    private TailorCustomRequestItemResponse ToBoardItem(
        CustomRequest request, string tailorId, IReadOnlyDictionary<string, string> covers, DateTimeOffset now)
    {
        var cover = request.Photos.OrderBy(p => p.CreatedAtUtc).FirstOrDefault();
        var match = request.FindMatchForTailor(tailorId);
        var myQuote = request.Quotes.FirstOrDefault(q =>
            string.Equals(q.TailorId, tailorId, StringComparison.Ordinal) && q.Status != CustomQuoteStatus.Withdrawn);
        return new TailorCustomRequestItemResponse(
            request.Id,
            request.Title,
            request.Description,
            request.Category,
            request.HasMaterial,
            request.City,
            request.CountryCode,
            match?.DistanceKm ?? 0,
            request.NeededBy,
            request.EffectiveStatus(now).ToString(),
            cover is null ? designSpecs.CoverUrl(request.DesignSpec) : PhotoUrl(cover),
            request.Photos.Count,
            myQuote is not null,
            myQuote is null ? null : ToQuote(request, myQuote, covers),
            request.ExpiresAtUtc,
            request.PublishedAtUtc ?? request.CreatedAtUtc);
    }
}

public sealed class CreateCustomRequest(
    ICustomRequestRepository repository,
    DesignSpecs designSpecs,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<CustomRequestDetailResponse>> HandleAsync(
        string customerUserId, CreateCustomRequestRequest request, CancellationToken ct = default)
    {
        DesignSpec? spec = null;
        if (!string.IsNullOrWhiteSpace(request.DesignIdeaId))
        {
            spec = await designSpecs.FindChosenAsync(customerUserId, request.DesignIdeaId.Trim(), ct);
            if (spec is null) return Error.Validation(DesignSpecs.NotChosen);
        }

        var now = clock.GetUtcNow();
        var (entity, problem) = CustomRequest.Create(
            customerUserId,
            request.Title,
            request.Description,
            request.Category,
            request.HasMaterial,
            request.NeededBy,
            request.Latitude,
            request.Longitude,
            request.City,
            request.CountryCode,
            now,
            spec);
        if (entity is null) return Error.Validation(problem!);

        repository.Add(entity);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);
        return await mapper.ToDetailAsync(entity, null, now, ct);
    }
}

public sealed class ManageCustomRequestPhotos(
    ICustomRequestRepository repository,
    IObjectStorage storage,
    TimeProvider clock)
{
    internal const int UploadLinkMinutes = 15;

    public async Task<Result<CustomRequestPhotoUploadResponse>> RequestUploadAsync(
        string customerUserId, string requestId, CustomRequestPhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!CustomRequest.AllowedPhotoContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", CustomRequest.AllowedPhotoContentTypes.Keys)}.");

        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || entity.CustomerUserId != customerUserId) return Error.NotFound();
        if (entity.Status != CustomRequestStatus.Draft)
            return Error.Conflict("Photos can only be added while the request is in Draft.");
        if (!entity.CanAddPhoto)
            return Error.Validation($"A custom request holds at most {CustomRequest.MaxPhotos} photos.");
        if (!storage.IsConfigured)
            return Error.Unavailable("Photo storage is not available right now. Please try again later.");

        var (photo, problem) = entity.AddPhoto(contentType, clock.GetUtcNow());
        if (photo is null) return Error.Validation(problem!);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        var url = storage.CreatePresignedPutUrl(photo.ObjectKey, photo.ContentType, UploadLinkMinutes);
        return new CustomRequestPhotoUploadResponse(photo.Id, url);
    }

    public async Task<Result<bool>> DeleteAsync(
        string customerUserId, string requestId, string photoId, CancellationToken ct = default)
    {
        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || entity.CustomerUserId != customerUserId) return Error.NotFound();
        if (entity.Status != CustomRequestStatus.Draft)
            return Error.Conflict("Photos can only be removed while the request is in Draft.");

        var removed = entity.RemovePhoto(photoId, clock.GetUtcNow());
        if (removed is null) return Error.NotFound();
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        if (storage.IsConfigured)
            await storage.DeleteObjectsAsync([removed.ObjectKey], ct);
        return true;
    }
}

public sealed class PublishCustomRequest(
    ICustomRequestRepository repository,
    ITailorMatchingService matching,
    ITailorDirectory tailors,
    INotificationPublisher notifications,
    IObjectStorage storage,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<PublishCustomRequestResponse>> HandleAsync(
        string customerUserId, string requestId, CancellationToken ct = default)
    {
        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || entity.CustomerUserId != customerUserId) return Error.NotFound();
        if (entity.Status != CustomRequestStatus.Draft)
            return Error.Conflict("Only a Draft request can be published.");
        if (!entity.HasPictures)
            return Error.Validation("Upload at least one design photo before publishing.");
        if (await SettleUploadsAsync(entity, ct) is { } unfinished) return unfinished;

        var matchQuery = new TailorMatchQuery(
            entity.Latitude,
            entity.Longitude,
            entity.Category,
            null,
            entity.NeededBy?.ToString("yyyy-MM-dd"),
            new PageRequest(1, CustomRequest.MaxMatchedTailors));
        var matchedResult = await matching.MatchAsync(matchQuery, ct);
        if (!matchedResult.IsSuccess) return matchedResult.Error!;

        var matchData = matchedResult.Value!;
        var tailorIds = matchData.Items.Select(i => i.TailorId).Distinct(StringComparer.Ordinal).ToList();
        var directoryEntries = await tailors.FindByIdsAsync(tailorIds, ct);

        var matches = new List<CustomRequestMatch>();
        foreach (var item in matchData.Items)
        {
            if (!directoryEntries.TryGetValue(item.TailorId, out var reference) || !reference.IsVerified) continue;
            matches.Add(CustomRequestMatch.Create(
                entity.Id,
                item.TailorId,
                reference.UserId,
                item.BusinessName,
                item.City,
                item.AverageRating,
                item.RatingCount,
                item.CompletedOrders,
                item.DistanceKm,
                item.Score));
        }

        if (matches.Count == 0) return Error.Conflict(NoTailorMatched(entity, matchData.SearchedRadiusKm));

        var now = clock.GetUtcNow();
        var problem = entity.Publish(matches, now);
        if (problem is not null) return Error.Conflict(problem);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        var materialNote = entity.HasMaterial ? "Customer has their own fabric." : "Tailor to supply material.";
        foreach (var match in entity.Matches)
        {
            await notifications.NotifyUserAsync(
                match.TailorUserId,
                "Tailor",
                "New custom design request",
                $"\"{entity.Title}\" in {entity.City} ({match.DistanceKm:0.#} km away). {materialNote} Send your quote.",
                ct: ct);
        }

        return new PublishCustomRequestResponse(
            await mapper.ToDetailAsync(entity, null, now, ct), matchData.SearchedRadiusKm, matchData.Widened);
    }

    /// <summary>
    /// Tailors quote from the photos, so every upload must have finished. One whose link is still valid may yet arrive;
    /// one whose link has expired never will and is left out.
    /// </summary>
    private async Task<Error?> SettleUploadsAsync(CustomRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var photo in request.Photos.ToList())
        {
            if (await storage.ExistsAsync(photo.ObjectKey, ct)) continue;
            if (now < photo.CreatedAtUtc.AddMinutes(ManageCustomRequestPhotos.UploadLinkMinutes))
                return Error.Conflict("A photo hasn't finished uploading. Try again in a few minutes.");
            request.RemovePhoto(photo.Id, now);
        }

        return request.HasPictures
            ? null
            : Error.Validation("The design photo never finished uploading. Close this request and post it again.");
    }

    // Nobody would ever see the request, so it stays a draft the customer can send again later.
    private static string NoTailorMatched(CustomRequest request, double searchedRadiusKm) =>
        $"No verified tailor within {searchedRadiusKm:0} km can take this request yet. It is saved as a draft, so you can send it again later.";
}

public sealed class ListMyCustomRequests(
    ICustomRequestQueries queries,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<PagedResponse<CustomRequestSummaryResponse>>> HandleAsync(
        string customerUserId, string? status, PageRequest page, CancellationToken ct = default)
    {
        CustomRequestStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<CustomRequestStatus>(status.Trim(), true, out var s))
                return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<CustomRequestStatus>())}.");
            parsedStatus = s;
        }

        var now = clock.GetUtcNow();
        var (items, total) = await queries.ListForCustomerAsync(customerUserId, parsedStatus, now, page, ct);
        return new PagedResponse<CustomRequestSummaryResponse>(
            items.Select(r => mapper.ToSummary(r, now)).ToList(), page.Page, page.PageSize, total);
    }
}

public sealed class GetCustomRequestDetail(
    ICustomRequestRepository repository,
    ITailorDirectory tailors,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<CustomRequestDetailResponse>> HandleAsync(
        string userId, string role, string requestId, CancellationToken ct = default)
    {
        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null) return Error.NotFound();

        var now = clock.GetUtcNow();
        if (string.Equals(role, "Customer", StringComparison.OrdinalIgnoreCase))
        {
            if (entity.CustomerUserId != userId) return Error.NotFound();
            return await mapper.ToDetailAsync(entity, null, now, ct);
        }

        if (string.Equals(role, "Tailor", StringComparison.OrdinalIgnoreCase))
        {
            var tailor = await tailors.FindByUserAsync(userId, ct);
            if (tailor is null || !tailor.IsVerified)
                return Error.Conflict("Verify your tailor studio to view custom design requests.");
            if (entity.Status == CustomRequestStatus.Draft || !entity.IsMatchedTailor(tailor.TailorId))
                return Error.NotFound();
            return await mapper.ToDetailAsync(entity, tailor.TailorId, now, ct);
        }

        return Error.Forbidden();
    }
}

public sealed class CloseCustomRequest(
    ICustomRequestRepository repository,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<CustomRequestDetailResponse>> HandleAsync(
        string customerUserId, string requestId, CancellationToken ct = default)
    {
        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || entity.CustomerUserId != customerUserId) return Error.NotFound();

        var now = clock.GetUtcNow();
        var problem = entity.Close(now);
        if (problem is not null) return Error.Conflict(problem);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        return await mapper.ToDetailAsync(entity, null, now, ct);
    }
}

public sealed class ListTailorCustomRequestBoard(
    ICustomRequestQueries queries,
    ITailorDirectory tailors,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<PagedResponse<TailorCustomRequestItemResponse>>> HandleAsync(
        string tailorUserId, bool? hasMaterial, string? category, bool quotedOnly, PageRequest page, CancellationToken ct = default)
    {
        var tailor = await tailors.FindByUserAsync(tailorUserId, ct);
        if (tailor is null || !tailor.IsVerified)
            return Error.Conflict("Verify your tailor studio to browse custom design requests.");

        string? cleanCategory = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            cleanCategory = CustomRequest.NormalizeCategory(category);
            if (cleanCategory is null)
                return Error.Validation($"category must be one of {string.Join(", ", CustomRequest.ValidCategories)}.");
        }

        var now = clock.GetUtcNow();
        var (items, total) = await queries.ListBoardForTailorAsync(tailor.TailorId, hasMaterial, cleanCategory, quotedOnly, now, page, ct);
        return new PagedResponse<TailorCustomRequestItemResponse>(
            await mapper.ToBoardAsync(items, tailor.TailorId, now, ct), page.Page, page.PageSize, total);
    }
}

public sealed class SubmitCustomQuote(
    ICustomRequestRepository repository,
    ITailorDirectory tailors,
    INotificationPublisher notifications,
    CustomRequestMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<CustomRequestQuoteResponse>> HandleAsync(
        string tailorUserId, string requestId, SubmitCustomQuoteRequest request, CancellationToken ct = default)
    {
        var tailor = await tailors.FindByUserAsync(tailorUserId, ct);
        if (tailor is null || !tailor.IsVerified)
            return Error.Conflict("Verify your tailor studio before submitting quotes.");

        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || entity.Status == CustomRequestStatus.Draft || !entity.IsMatchedTailor(tailor.TailorId))
            return Error.NotFound();

        var now = clock.GetUtcNow();
        var (quote, created, problem, isConflict) = entity.UpsertQuote(
            tailor.TailorId, tailorUserId, request.Description, request.TurnaroundDays, request.PriceMinor, now);
        if (quote is null)
            return isConflict ? Error.Conflict(problem!) : Error.Validation(problem!);

        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        var response = await mapper.ToQuoteAsync(entity, quote, ct);
        if (created)
        {
            var naira = (quote.PriceMinor / 100m).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            await notifications.NotifyUserAsync(
                entity.CustomerUserId,
                "Customer",
                "New quote on your design",
                $"{response.TailorBusinessName} quoted ₦{naira} ({quote.TurnaroundDays} days) for \"{entity.Title}\".",
                ct: ct);
        }

        return response;
    }
}

public sealed class WithdrawCustomQuote(
    ICustomRequestRepository repository,
    ITailorDirectory tailors,
    TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(
        string tailorUserId, string requestId, CancellationToken ct = default)
    {
        var tailor = await tailors.FindByUserAsync(tailorUserId, ct);
        if (tailor is null || !tailor.IsVerified)
            return Error.Conflict("Verify your tailor studio to manage quotes.");

        var entity = await repository.FindAsync(requestId, ct);
        if (entity is null || !entity.IsMatchedTailor(tailor.TailorId)) return Error.NotFound();

        var (removed, problem, isConflict) = entity.WithdrawQuote(tailor.TailorId, clock.GetUtcNow());
        if (!removed)
            return isConflict ? Error.Conflict(problem!) : Error.NotFound(problem!);

        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);
        return true;
    }
}
