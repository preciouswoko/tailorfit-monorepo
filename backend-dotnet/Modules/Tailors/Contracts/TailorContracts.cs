namespace TailorFit.Modules.Tailors.Contracts;

public record TailorAddressDto(string Line, string City, string? Region, string CountryCode, string? PostalCode);

/// <summary>Optional social media accounts, shown to admins as KYC evidence. Handles may start with "@".</summary>
public record SocialHandlesDto(string? Instagram, string? TikTok, string? Facebook, string? X, string? Website);

/// <summary>
/// Creates or replaces the caller's business details. <see cref="PriceBand"/> is Budget, Standard or Premium.
/// Omitting <see cref="SocialHandles"/> clears them, like every other field of this full replacement.
/// </summary>
public record SaveTailorProfileRequest(
    string BusinessName,
    string? Bio,
    TailorAddressDto Address,
    double Latitude,
    double Longitude,
    string PriceBand,
    int LeadTimeDays,
    SocialHandlesDto? SocialHandles = null,
    string? BusinessPhone = null);

/// <summary>
/// The full profile, for its owner and for admins. <see cref="KycDocumentResponse.DownloadUrl"/> is set only for admins.
/// Customers get <see cref="TailorPublicProfile"/> instead, which has no street address, coordinates or KYC data.
/// </summary>
public record TailorProfileResponse(
    string TailorId,
    string UserId,
    string BusinessName,
    string? Bio,
    TailorAddressDto Address,
    double Latitude,
    double Longitude,
    string PriceBand,
    int LeadTimeDays,
    SocialHandlesDto SocialHandles,
    string Status,
    string? RejectionReason,
    IReadOnlyList<TailorPhotoResponse> Photos,
    IReadOnlyList<KycDocumentResponse> KycDocuments,
    IReadOnlyList<string> MissingKycDocuments,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    string? BusinessPhone = null);

/// <summary><see cref="Url"/> is a short-lived pre-signed link, or null when photo storage is not configured.</summary>
public record TailorPhotoResponse(string PhotoId, string? Url);

public record KycDocumentResponse(string DocumentId, string Type, string ContentType, DateTimeOffset UploadedAtUtc, string? DownloadUrl);

public record PhotoUploadRequest(string ContentType);
public record PhotoUploadResponse(string PhotoId, string UploadUrl);
public record VideoUploadRequest(string ContentType);
public record VideoUploadResponse(string ObjectKey, string UploadUrl);

/// <summary><see cref="Type"/> is GovernmentId, BusinessRegistration or Portfolio.</summary>
public record KycUploadRequest(string Type, string ContentType);
public record KycUploadResponse(string DocumentId, string Type, string UploadUrl);

/// <summary>A verified tailor in browse results.</summary>
public record TailorSummary(
    string TailorId,
    string BusinessName,
    string City,
    string? Region,
    string CountryCode,
    string PriceBand,
    int LeadTimeDays,
    string? CoverPhotoUrl);

/// <summary>What customers see of a verified tailor.</summary>
public record TailorPublicProfile(
    string TailorId,
    string BusinessName,
    string? Bio,
    string City,
    string? Region,
    string CountryCode,
    string PriceBand,
    int LeadTimeDays,
    IReadOnlyList<TailorPhotoResponse> Photos);

/// <summary>A profile in the admin review queue.</summary>
public record TailorReviewSummary(
    string TailorId,
    string UserId,
    string BusinessName,
    string City,
    string CountryCode,
    string Status,
    int KycDocumentCount,
    DateTimeOffset? SubmittedAtUtc);

public record RejectTailorRequest(string Reason);

public record SaveDesignRequest(
    string? Title, string? Description, string? Category, long? PriceMinor, int? TurnaroundDays, bool? IsAvailable);

public record DesignPhotoResponse(string PhotoId, string? Url);

public record DesignResponse(
    string DesignId,
    string TailorId,
    string Title,
    string? Description,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    bool IsAvailable,
    string Status,
    IReadOnlyList<DesignPhotoResponse> Photos,
    int CompletedOrders,
    double? AverageRating,
    int RatingCount,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? VideoUrl = null);

public record DesignSummary(
    string DesignId,
    string TailorId,
    string TailorBusinessName,
    string TailorCity,
    string TailorCountryCode,
    string Title,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    bool IsAvailable,
    string? CoverPhotoUrl,
    int CompletedOrders,
    double? AverageRating,
    int RatingCount,
    bool HasVideo = false);

public record DesignDetail(
    string DesignId,
    string TailorId,
    string TailorBusinessName,
    string TailorCity,
    string TailorCountryCode,
    string Title,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    bool IsAvailable,
    string? CoverPhotoUrl,
    int CompletedOrders,
    double? AverageRating,
    int RatingCount,
    string? Description,
    IReadOnlyList<DesignPhotoResponse> Photos,
    string? VideoUrl = null);
