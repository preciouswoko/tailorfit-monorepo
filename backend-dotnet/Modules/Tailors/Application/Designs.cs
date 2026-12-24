using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

public interface IDesignRepository
{
    /// <summary>One of the tailor's designs that is not Archived, with photos, tracked for changes.</summary>
    Task<Design?> FindOwnAsync(string tailorProfileId, string designId, CancellationToken ct = default);

    /// <summary>The tailor's designs that are not Archived, newest first.</summary>
    Task<(IReadOnlyList<Design> Items, int Total)> ListOwnAsync(
        string tailorProfileId, DesignStatus? status, PageRequest page, CancellationToken ct = default);

    Task<int> CountActiveAsync(string tailorProfileId, CancellationToken ct = default);

    /// <summary>Published designs of Verified tailors that match.</summary>
    Task<(IReadOnlyList<DesignListing> Items, int Total)> SearchPublicAsync(DesignQuery query, CancellationToken ct = default);

    /// <summary>One Published design of a Verified tailor, or null.</summary>
    Task<DesignListing?> FindPublicAsync(string designId, CancellationToken ct = default);

    void Add(Design design);

    /// <summary>Saves, or returns false when another request changed the design first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public enum DesignSort
{
    Newest,
    PriceLow,
    PriceHigh,
    BestSelling
}

public sealed record DesignQuery(
    PageRequest Page,
    DesignSort Sort = DesignSort.Newest,
    string? Search = null,
    DesignCategory? Category = null,
    string? City = null,
    string? CountryCode = null,
    long? MinPrice = null,
    long? MaxPrice = null,
    int? MaxTurnaroundDays = null,
    bool IncludeUnavailable = false,
    string? TailorId = null);

public sealed record DesignPhotoRef(string Id, string ObjectKey);

/// <summary>A public design with the tailor details a card shows. Photos are oldest first.</summary>
public sealed record DesignListing(
    Design Design, string TailorBusinessName, string TailorCity, string TailorCountryCode, IReadOnlyList<DesignPhotoRef> Photos);

/// <summary>Builds design responses. Photo links are pre-signed GET URLs that expire.</summary>
public sealed class DesignMapper(IObjectStorage storage)
{
    private const int PhotoLinkMinutes = 60;

    public DesignResponse ToResponse(Design d) => new(
        d.Id, d.TailorProfileId, d.Title, d.Description, d.Category.ToString(), d.PriceMinor, Design.Currency,
        d.TurnaroundDays, d.IsAvailable, d.Status.ToString(),
        d.Photos.OrderBy(p => p.CreatedAtUtc).Select(p => new DesignPhotoResponse(p.Id, Link(p.ObjectKey))).ToList(),
        d.CompletedOrders, d.AverageRating, d.RatingCount, d.PublishedAtUtc, d.CreatedAtUtc, d.UpdatedAtUtc,
        d.HasVideo ? Link(d.VideoObjectKey!) : null);

    public DesignSummary ToSummary(DesignListing l) => new(
        l.Design.Id, l.Design.TailorProfileId, l.TailorBusinessName, l.TailorCity, l.TailorCountryCode, l.Design.Title,
        l.Design.Category.ToString(), l.Design.PriceMinor, Design.Currency, l.Design.TurnaroundDays, l.Design.IsAvailable,
        l.Photos.Count > 0 ? Link(l.Photos[0].ObjectKey) : null,
        l.Design.CompletedOrders, l.Design.AverageRating, l.Design.RatingCount, l.Design.HasVideo);

    /// <param name="videoReady">False when the video's upload never finished, so customers aren't offered a dead link.</param>
    public DesignDetail ToDetail(DesignListing l, bool videoReady)
    {
        var s = ToSummary(l);
        return new DesignDetail(
            s.DesignId, s.TailorId, s.TailorBusinessName, s.TailorCity, s.TailorCountryCode, s.Title, s.Category,
            s.PriceMinor, s.Currency, s.TurnaroundDays, s.IsAvailable, s.CoverPhotoUrl, s.CompletedOrders,
            s.AverageRating, s.RatingCount, l.Design.Description,
            l.Photos.Select(p => new DesignPhotoResponse(p.Id, Link(p.ObjectKey))).ToList(),
            videoReady && l.Design.HasVideo ? Link(l.Design.VideoObjectKey!) : null);
    }

    private string? Link(string objectKey) => storage.IsConfigured ? storage.CreatePresignedGetUrl(objectKey, PhotoLinkMinutes) : null;
}

internal static class DesignMessages
{
    public const string ChangedConcurrently = "The design was changed by another request. Reload and try again.";
}

/// <summary>The tailor's own catalogue: list, read, add, change, archive, publish and photos.</summary>
public sealed class ListMyDesigns(ITailorProfileRepository profiles, IDesignRepository designs, DesignMapper mapper)
{
    public async Task<Result<PagedResponse<DesignResponse>>> HandleAsync(
        string userId, string? status, PageRequest page, CancellationToken ct = default)
    {
        DesignStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!WireEnum.TryParse<DesignStatus>(status, out var parsed) || parsed == DesignStatus.Archived)
                return Error.Validation("status must be Draft or Published.");
            filter = parsed;
        }

        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);

        var (items, total) = await designs.ListOwnAsync(profile.Id, filter, page, ct);
        return new PagedResponse<DesignResponse>(items.Select(mapper.ToResponse).ToList(), page.Page, page.PageSize, total);
    }
}

public sealed class GetMyDesign(MyDesigns mine, DesignMapper mapper)
{
    public async Task<Result<DesignResponse>> HandleAsync(string userId, string designId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        return design is null ? error! : mapper.ToResponse(design);
    }
}

public sealed class CreateDesign(
    ITailorProfileRepository profiles, IDesignRepository designs, DesignMapper mapper, TimeProvider clock)
{
    public async Task<Result<DesignResponse>> HandleAsync(string userId, SaveDesignRequest request, CancellationToken ct = default)
    {
        var (details, invalid) = Design.Validate(
            request.Title, request.Description, request.Category, request.PriceMinor, request.TurnaroundDays, request.IsAvailable);
        if (details is null) return Error.Validation(invalid);

        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (await designs.CountActiveAsync(profile.Id, ct) >= Design.MaxPerTailor)
            return Error.Conflict($"A catalogue holds at most {Design.MaxPerTailor} designs. Archive one first.");

        var design = Design.Create(profile.Id, details, clock.GetUtcNow());
        designs.Add(design);
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return mapper.ToResponse(design);
    }
}

public sealed class UpdateDesign(MyDesigns mine, IDesignRepository designs, DesignMapper mapper, TimeProvider clock)
{
    public async Task<Result<DesignResponse>> HandleAsync(
        string userId, string designId, SaveDesignRequest request, CancellationToken ct = default)
    {
        var (details, invalid) = Design.Validate(
            request.Title, request.Description, request.Category, request.PriceMinor, request.TurnaroundDays, request.IsAvailable);
        if (details is null) return Error.Validation(invalid);

        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;

        design.Update(details, clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return mapper.ToResponse(design);
    }
}

/// <summary>Archives: customers stop seeing it, photos stay so past orders can still show it.</summary>
public sealed class ArchiveDesign(MyDesigns mine, IDesignRepository designs, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string designId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;

        design.Archive(clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return true;
    }
}

/// <summary>Publishing needs at least one photo whose upload really reached storage.</summary>
public sealed class PublishDesign(MyDesigns mine, IDesignRepository designs, IObjectStorage storage, DesignMapper mapper, TimeProvider clock)
{
    public async Task<Result<DesignResponse>> HandleAsync(string userId, string designId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var finished = false;
        foreach (var photo in design.Photos)
        {
            if (await storage.ExistsAsync(photo.ObjectKey, ct)) { finished = true; break; }
        }
        if (!finished) return Error.Validation("Upload at least one photo of the design before publishing it.");

        design.Publish(clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return mapper.ToResponse(design);
    }
}

public sealed class UnpublishDesign(MyDesigns mine, IDesignRepository designs, DesignMapper mapper, TimeProvider clock)
{
    public async Task<Result<DesignResponse>> HandleAsync(string userId, string designId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;

        design.Unpublish(clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return mapper.ToResponse(design);
    }
}

public sealed class RequestDesignPhotoUpload(MyDesigns mine, IDesignRepository designs, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<PhotoUploadResponse>> HandleAsync(
        string userId, string designId, PhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!TailorPhoto.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", TailorPhoto.AllowedContentTypes.Keys)}.");

        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;
        if (!design.CanAddPhoto) return Error.Conflict($"A design holds at most {Design.MaxPhotos} photos. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = design.AddPhoto(contentType, clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        return new PhotoUploadResponse(photo.Id, storage.CreatePresignedPutUrl(photo.ObjectKey, contentType));
    }
}

/// <summary>
/// Removes the photo from the design, and its stored file unless an order still shows it. The last photo going unpublishes
/// the design.
/// </summary>
public sealed class RemoveDesignPhoto(
    MyDesigns mine, IDesignRepository designs, IObjectStorage storage, IEnumerable<IDesignPhotoUse> uses, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string designId, string photoId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = design.RemovePhoto(photoId, clock.GetUtcNow());
        if (photo is null) return Error.NotFound();

        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        foreach (var use in uses)
        {
            if (await use.IsInUseAsync(design.Id, photo.ObjectKey, ct)) return true;
        }
        await storage.DeleteObjectsAsync([photo.ObjectKey], ct);
        return true;
    }
}

/// <summary>Creates a pre-signed PUT URL for the design's single optional showcase video, replacing any prior video.</summary>
public sealed class RequestDesignVideoUpload(MyDesigns mine, IDesignRepository designs, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<VideoUploadResponse>> HandleAsync(
        string userId, string designId, VideoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!Design.AllowedVideoContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", Design.AllowedVideoContentTypes.Keys)}.");

        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var previousKey = design.SetVideo(contentType, clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        if (previousKey is not null) await storage.DeleteObjectsAsync([previousKey], ct);

        return new VideoUploadResponse(design.VideoObjectKey!, storage.CreatePresignedPutUrl(design.VideoObjectKey!, contentType));
    }
}

/// <summary>Removes the optional showcase video from the design and deletes the file from storage.</summary>
public sealed class RemoveDesignVideo(MyDesigns mine, IDesignRepository designs, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string designId, CancellationToken ct = default)
    {
        var (design, error) = await mine.FindAsync(userId, designId, ct);
        if (design is null) return error!;
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var previousKey = design.RemoveVideo(clock.GetUtcNow());
        if (previousKey is null) return Error.NotFound();

        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([previousKey], ct);
        return true;
    }
}

/// <summary>Finds one of the caller's own designs; anything else is 404, so ids of other tailors' designs leak nothing.</summary>
public sealed class MyDesigns(ITailorProfileRepository profiles, IDesignRepository designs)
{
    public async Task<(Design? Design, Error? Error)> FindAsync(string userId, string designId, CancellationToken ct)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return (null, Error.NotFound(Messages.NoProfile));
        var design = await designs.FindOwnAsync(profile.Id, designId, ct);
        return design is null ? (null, Error.NotFound()) : (design, null);
    }
}

/// <summary>Customer browse and search over Published designs of Verified tailors.</summary>
public sealed class BrowseDesigns(IDesignRepository designs, DesignMapper mapper)
{
    public const int MaxSearchLength = 100;

    public async Task<Result<PagedResponse<DesignSummary>>> HandleAsync(
        string? search, string? category, string? city, string? countryCode, long? minPrice, long? maxPrice,
        int? maxTurnaroundDays, bool includeUnavailable, string? sort, PageRequest page, CancellationToken ct = default)
    {
        if (search?.Length > MaxSearchLength) return Error.Validation($"search is at most {MaxSearchLength} characters.");
        var (parsedCategory, categoryError) = DesignFilters.Category(category);
        if (categoryError is not null) return categoryError;

        var parsedSort = DesignSort.Newest;
        if (!string.IsNullOrWhiteSpace(sort) && !WireEnum.TryParse(sort, out parsedSort))
            return Error.Validation("sort must be newest, priceLow, priceHigh or bestSelling.");
        if (minPrice is < 0 || maxPrice is < 0 || minPrice > maxPrice)
            return Error.Validation("minPrice and maxPrice are kobo amounts, and minPrice can't be above maxPrice.");
        if (maxTurnaroundDays is < 1) return Error.Validation("maxTurnaroundDays must be at least 1.");

        var query = new DesignQuery(
            page, parsedSort, DesignFilters.Text(search), parsedCategory, DesignFilters.Text(city),
            DesignFilters.Text(countryCode)?.ToUpperInvariant(), minPrice, maxPrice, maxTurnaroundDays, includeUnavailable);
        return await DesignFilters.PageAsync(designs, mapper, query, ct);
    }
}

/// <summary>Available designs ranked by completed orders, then average rating, then newest.</summary>
public sealed class ListBestSellers(IDesignRepository designs, DesignMapper mapper)
{
    public async Task<Result<PagedResponse<DesignSummary>>> HandleAsync(
        string? category, string? city, string? countryCode, PageRequest page, CancellationToken ct = default)
    {
        var (parsedCategory, categoryError) = DesignFilters.Category(category);
        if (categoryError is not null) return categoryError;

        var query = new DesignQuery(
            page, DesignSort.BestSelling, Category: parsedCategory, City: DesignFilters.Text(city),
            CountryCode: DesignFilters.Text(countryCode)?.ToUpperInvariant());
        return await DesignFilters.PageAsync(designs, mapper, query, ct);
    }
}

/// <summary>A verified tailor's published designs for their profile page, unavailable ones included.</summary>
public sealed class ListTailorDesigns(ITailorProfileRepository profiles, IDesignRepository designs, DesignMapper mapper)
{
    public async Task<Result<PagedResponse<DesignSummary>>> HandleAsync(string tailorId, PageRequest page, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is not { Status: VerificationStatus.Verified }) return Error.NotFound();

        return await DesignFilters.PageAsync(
            designs, mapper, new DesignQuery(page, IncludeUnavailable: true, TailorId: tailorId), ct);
    }
}

public sealed class GetDesign(IDesignRepository designs, DesignMapper mapper, IObjectStorage storage, ILogger<GetDesign> logger)
{
    public async Task<Result<DesignDetail>> HandleAsync(string designId, CancellationToken ct = default)
    {
        var listing = await designs.FindPublicAsync(designId, ct);
        return listing is null ? Error.NotFound() : mapper.ToDetail(listing, await IsVideoReadyAsync(listing.Design, ct));
    }

    private async Task<bool> IsVideoReadyAsync(Design design, CancellationToken ct)
    {
        if (!design.HasVideo || !storage.IsConfigured) return false;
        try
        {
            return await storage.ExistsAsync(design.VideoObjectKey!, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Customers can still order while storage is down; the design just shows without its video.
            logger.LogWarning(ex, "Couldn't check the video of design {DesignId}.", design.Id);
            return false;
        }
    }
}

internal static class DesignFilters
{
    public static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static (DesignCategory? Category, Error? Error) Category(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return (null, null);
        return WireEnum.TryParse<DesignCategory>(category, out var parsed)
            ? (parsed, null)
            : (null, Error.Validation($"category must be one of {WireEnum.Names<DesignCategory>()}."));
    }

    public static async Task<Result<PagedResponse<DesignSummary>>> PageAsync(
        IDesignRepository designs, DesignMapper mapper, DesignQuery query, CancellationToken ct)
    {
        var (items, total) = await designs.SearchPublicAsync(query, ct);
        return new PagedResponse<DesignSummary>(items.Select(mapper.ToSummary).ToList(), query.Page.Page, query.Page.PageSize, total);
    }
}
