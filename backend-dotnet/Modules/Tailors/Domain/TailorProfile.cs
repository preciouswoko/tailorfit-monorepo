namespace TailorFit.Modules.Tailors.Domain;

/// <summary>
/// A tailor's business profile and verification. Customers only ever see Verified profiles. A tailor edits KYC
/// documents while in Draft or Rejected, submits them for review (Pending), and an admin verifies or rejects.
/// Methods guard their rules with <see cref="InvalidOperationException"/>; use cases check the matching Can* first.
/// </summary>
public sealed class TailorProfile
{
    public const int MaxPhotos = 12;
    public const int MaxRejectionReasonLength = 500;

    private readonly List<TailorPhoto> _photos = [];
    private readonly List<KycDocument> _kycDocuments = [];

    private TailorProfile() { }

    public string Id { get; private set; } = Ids.New("TLR");
    public string UserId { get; private set; } = string.Empty;
    public string BusinessName { get; private set; } = string.Empty;
    public string? Bio { get; private set; }
    public string AddressLine { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public string? Region { get; private set; }
    public string CountryCode { get; private set; } = string.Empty;
    public string? PostalCode { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public PriceBand PriceBand { get; private set; }
    public int LeadTimeDays { get; private set; }
    public string? InstagramHandle { get; private set; }
    public string? TikTokHandle { get; private set; }
    public string? FacebookHandle { get; private set; }
    public string? XHandle { get; private set; }
    public string? WebsiteUrl { get; private set; }
    /// <summary>The shop's phone for riders at handovers, in E.164 form. Optional; riders fall back to the account phone.</summary>
    public string? BusinessPhone { get; private set; }
    public VerificationStatus Status { get; private set; } = VerificationStatus.Draft;
    public string? RejectionReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? SubmittedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public IReadOnlyList<TailorPhoto> Photos => _photos;
    public IReadOnlyList<KycDocument> KycDocuments => _kycDocuments;

    public SocialHandles SocialHandles => new(InstagramHandle, TikTokHandle, FacebookHandle, XHandle, WebsiteUrl);

    public bool CanEditKyc => Status is VerificationStatus.Draft or VerificationStatus.Rejected;
    public bool CanAddPhoto => _photos.Count < MaxPhotos;
    public bool IsAwaitingReview => Status == VerificationStatus.Pending;
    public bool CanReject => Status is VerificationStatus.Pending or VerificationStatus.Verified;

    public static TailorProfile Create(string userId, TailorDetails details, DateTimeOffset now)
    {
        var profile = new TailorProfile { UserId = userId, CreatedAtUtc = now };
        profile.UpdateDetails(details, now);
        return profile;
    }

    /// <summary>
    /// Replaces the details. A Verified tailor who changes who or where they are (business name or address) goes back
    /// to Pending, hidden from customers until an admin approves again. Returns true when that happened.
    /// </summary>
    public bool UpdateDetails(TailorDetails details, DateTimeOffset now)
    {
        var needsReview = Status == VerificationStatus.Verified && ChangesIdentity(details);

        BusinessName = details.BusinessName;
        Bio = details.Bio;
        AddressLine = details.Address.Line;
        City = details.Address.City;
        Region = details.Address.Region;
        CountryCode = details.Address.CountryCode;
        PostalCode = details.Address.PostalCode;
        Latitude = details.Location.Latitude;
        Longitude = details.Location.Longitude;
        PriceBand = details.PriceBand;
        LeadTimeDays = details.LeadTimeDays;
        InstagramHandle = details.SocialHandles.Instagram;
        TikTokHandle = details.SocialHandles.TikTok;
        FacebookHandle = details.SocialHandles.Facebook;
        XHandle = details.SocialHandles.X;
        WebsiteUrl = details.SocialHandles.Website;
        BusinessPhone = details.BusinessPhone;
        UpdatedAtUtc = now;

        if (needsReview)
        {
            Status = VerificationStatus.Pending;
            SubmittedAtUtc = now;
        }

        return needsReview;
    }

    public bool ChangesIdentityDetails(TailorDetails d) => ChangesIdentity(d);

    private bool ChangesIdentity(TailorDetails d) =>
        d.BusinessName != BusinessName
        || d.Address.Line != AddressLine
        || d.Address.City != City
        || d.Address.Region != Region
        || d.Address.CountryCode != CountryCode;

    public TailorPhoto AddPhoto(string contentType, DateTimeOffset now)
    {
        if (!CanAddPhoto) throw new InvalidOperationException($"A profile holds at most {MaxPhotos} photos.");

        var photo = TailorPhoto.Create(Id, contentType, now);
        _photos.Add(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    public TailorPhoto? RemovePhoto(string photoId, DateTimeOffset now)
    {
        var photo = _photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return null;

        _photos.Remove(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    public bool HasRoomFor(KycDocumentType type) =>
        _kycDocuments.Count(d => d.Type == type) < KycRules.MaxDocumentsOf(type);

    public KycDocument AddKycDocument(KycDocumentType type, string contentType, DateTimeOffset now, bool allowAnyStatus = false)
    {
        if (!allowAnyStatus && !CanEditKyc) throw new InvalidOperationException($"KYC documents are locked while {Status}.");
        if (!HasRoomFor(type)) throw new InvalidOperationException($"At most {KycRules.MaxDocumentsOf(type)} {type} documents.");

        var document = KycDocument.Create(Id, type, contentType, now);
        _kycDocuments.Add(document);
        UpdatedAtUtc = now;
        return document;
    }

    public KycDocument? RemoveKycDocument(string documentId, DateTimeOffset now, bool allowAnyStatus = false)
    {
        if (!allowAnyStatus && !CanEditKyc) throw new InvalidOperationException($"KYC documents are locked while {Status}.");

        var document = _kycDocuments.FirstOrDefault(d => d.Id == documentId);
        if (document is null) return null;

        _kycDocuments.Remove(document);
        UpdatedAtUtc = now;
        return document;
    }

    /// <summary>Required document types that have no upload yet.</summary>
    public IReadOnlyList<KycDocumentType> MissingKycDocuments() =>
        KycRules.Required.Where(type => _kycDocuments.All(d => d.Type != type)).ToList();

    public void SubmitForVerification(DateTimeOffset now)
    {
        if (!CanEditKyc) throw new InvalidOperationException($"Cannot submit while {Status}.");
        if (MissingKycDocuments().Count > 0) throw new InvalidOperationException("Required KYC documents are missing.");

        Status = VerificationStatus.Pending;
        RejectionReason = null;
        SubmittedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Verify(DateTimeOffset now)
    {
        if (!IsAwaitingReview) throw new InvalidOperationException($"Only a Pending profile can be verified, not {Status}.");

        Status = VerificationStatus.Verified;
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Reject(string reason, DateTimeOffset now)
    {
        if (!CanReject) throw new InvalidOperationException($"Only a Pending or Verified profile can be rejected, not {Status}.");
        if (!IsValidRejectionReason(reason)) throw new ArgumentException("A rejection needs a reason.", nameof(reason));

        Status = VerificationStatus.Rejected;
        RejectionReason = reason.Trim();
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>The shop name every closed profile shows from now on.</summary>
    public const string ClosedBusinessName = "Former TailorFit tailor";

    /// <summary>
    /// The tailor deleted their account (T41b). The profile stops being Verified, so customers never see it again; the
    /// shop name, bio, street address, phone, social links and exact pin go, and portfolio photos are removed (the
    /// caller deletes the files it returns). KYC documents stay until <see cref="PurgeKycDocuments"/>.
    /// </summary>
    public IReadOnlyList<TailorPhoto> CloseForDeletedAccount(DateTimeOffset now)
    {
        Status = VerificationStatus.Rejected;
        RejectionReason = "Account deleted";
        BusinessName = ClosedBusinessName;
        Bio = null;
        AddressLine = string.Empty;
        PostalCode = null;
        Latitude = Math.Round(Latitude, 2);
        Longitude = Math.Round(Longitude, 2);
        InstagramHandle = TikTokHandle = FacebookHandle = XHandle = WebsiteUrl = BusinessPhone = null;
        var removed = _photos.ToList();
        _photos.Clear();
        UpdatedAtUtc = now;
        return removed;
    }

    /// <summary>The identity documents' retention period has ended; the caller deletes the files it returns.</summary>
    public IReadOnlyList<KycDocument> PurgeKycDocuments(DateTimeOffset now)
    {
        var removed = _kycDocuments.ToList();
        _kycDocuments.Clear();
        UpdatedAtUtc = now;
        return removed;
    }

    public static bool IsValidRejectionReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxRejectionReasonLength;
}

public enum VerificationStatus
{
    Draft,
    Pending,
    Verified,
    Rejected
}

public enum PriceBand
{
    Budget,
    Standard,
    Premium
}

internal static class Ids
{
    public static string New(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
}
