using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>Builds responses. Photo and document links are pre-signed GET URLs that expire.</summary>
public sealed class TailorMapper(IObjectStorage storage)
{
    private const int PhotoLinkMinutes = 60;
    private const int KycLinkMinutes = 10;

    public TailorProfileResponse ToProfile(TailorProfile p, bool includeKycLinks) => new(
        p.Id,
        p.UserId,
        p.BusinessName,
        p.Bio,
        new TailorAddressDto(p.AddressLine, p.City, p.Region, p.CountryCode, p.PostalCode),
        p.Latitude,
        p.Longitude,
        p.PriceBand.ToString(),
        p.LeadTimeDays,
        new SocialHandlesDto(p.InstagramHandle, p.TikTokHandle, p.FacebookHandle, p.XHandle, p.WebsiteUrl),
        p.Status.ToString(),
        p.RejectionReason,
        Photos(p),
        p.KycDocuments
            .OrderBy(d => d.CreatedAtUtc)
            .Select(d => new KycDocumentResponse(
                d.Id, d.Type.ToString(), d.ContentType, d.CreatedAtUtc,
                includeKycLinks ? Link(d.ObjectKey, KycLinkMinutes) : null))
            .ToList(),
        p.MissingKycDocuments().Select(t => t.ToString()).ToList(),
        p.SubmittedAtUtc,
        p.ReviewedAtUtc,
        p.BusinessPhone);

    public TailorPublicProfile ToPublic(TailorProfile p) => new(
        p.Id, p.BusinessName, p.Bio, p.City, p.Region, p.CountryCode, p.PriceBand.ToString(), p.LeadTimeDays, Photos(p));

    public TailorSummary ToSummary(TailorProfile p) => new(
        p.Id, p.BusinessName, p.City, p.Region, p.CountryCode, p.PriceBand.ToString(), p.LeadTimeDays,
        p.Photos.OrderBy(x => x.CreatedAtUtc).Select(x => Link(x.ObjectKey, PhotoLinkMinutes)).FirstOrDefault());

    public static TailorReviewSummary ToReviewSummary(TailorProfile p) => new(
        p.Id, p.UserId, p.BusinessName, p.City, p.CountryCode, p.Status.ToString(), p.KycDocuments.Count, p.SubmittedAtUtc);

    private List<TailorPhotoResponse> Photos(TailorProfile p) =>
        p.Photos.OrderBy(x => x.CreatedAtUtc).Select(x => new TailorPhotoResponse(x.Id, Link(x.ObjectKey, PhotoLinkMinutes))).ToList();

    public string? PhotoLink(string? objectKey) =>
        objectKey is null ? null : Link(objectKey, PhotoLinkMinutes);

    private string? Link(string objectKey, int minutes) =>
        storage.IsConfigured ? storage.CreatePresignedGetUrl(objectKey, minutes) : null;
}

/// <summary>Parses the string enums used on the wire. Numeric strings are refused.</summary>
internal static class WireEnum
{
    public static bool TryParse<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out result);
    }

    public static string Names<T>() where T : struct, Enum => string.Join(", ", Enum.GetNames<T>());
}

internal static class Messages
{
    public const string NoProfile = "Create your tailor profile first (PUT /api/tailors/me).";
    public const string ChangedConcurrently = "The profile was changed by another request. Reload and try again.";
    public const string StorageUnavailable = "Photo storage is not configured.";
}
