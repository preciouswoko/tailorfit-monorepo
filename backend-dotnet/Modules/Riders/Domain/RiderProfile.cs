namespace TailorFit.Modules.Riders.Domain;

/// <summary>
/// A rider's delivery profile and KYC state. Only a Verified rider can go online, and a Verified rider whose vehicle,
/// licence or operating zone changes goes back to Pending (and offline) for a fresh review.
/// Methods guard their rules with <see cref="InvalidOperationException"/>; use cases check the matching Can* first.
/// </summary>
public sealed class RiderProfile
{
    public const int MaxRejectionReasonLength = 500;
    public static readonly TimeSpan LocationPingInterval = TimeSpan.FromSeconds(10);

    /// <summary>An online rider whose app sends nothing for this long is taken offline, so dispatch never offers them a trip.</summary>
    public static readonly TimeSpan PresenceTimeout = TimeSpan.FromMinutes(2);

    private readonly List<RiderDocument> _documents = [];

    private RiderProfile() { }

    public string Id { get; private set; } = Ids.New("RDR");
    public string UserId { get; private set; } = string.Empty;
    public VehicleType VehicleType { get; private set; }
    public string PlateNumber { get; private set; } = string.Empty;
    public string LicenceNumber { get; private set; } = string.Empty;
    public DateOnly LicenceExpiry { get; private set; }
    public string City { get; private set; } = string.Empty;
    public string CountryCode { get; private set; } = string.Empty;
    public RiderVerificationStatus Status { get; private set; } = RiderVerificationStatus.Draft;
    public string? RejectionReason { get; private set; }
    public bool IsOnline { get; private set; }
    public DateTimeOffset? OnlineSinceUtc { get; private set; }
    public DateTimeOffset? LastLocationPingAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? SubmittedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public IReadOnlyList<RiderDocument> Documents => _documents;

    public bool CanEditKyc => Status is RiderVerificationStatus.Draft or RiderVerificationStatus.Rejected;
    public bool IsAwaitingReview => Status == RiderVerificationStatus.Pending;
    public bool CanReject => Status is RiderVerificationStatus.Pending or RiderVerificationStatus.Verified;
    public bool IsLicenceExpired(DateOnly today) => LicenceExpiry < today;
    public bool CanGoOnline(DateOnly today) => Status == RiderVerificationStatus.Verified && !IsLicenceExpired(today);
    public DateTimeOffset? NextPingAfterUtc => LastLocationPingAtUtc?.Add(LocationPingInterval);

    /// <summary>The last sign of life from the rider's app: the latest ping, or going online if they haven't pinged yet.</summary>
    public DateTimeOffset? LastSeenAtUtc => LastLocationPingAtUtc ?? OnlineSinceUtc;

    public bool HasGoneQuiet(DateTimeOffset now) => IsOnline && LastSeenAtUtc is { } seen && now - seen > PresenceTimeout;

    public static RiderProfile Create(string userId, RiderDetails details, DateTimeOffset now)
    {
        var profile = new RiderProfile { UserId = userId, CreatedAtUtc = now };
        profile.Apply(details, now);
        return profile;
    }

    /// <summary>
    /// Replaces the vehicle and operating details. A Verified rider whose identity documents or zone change goes back
    /// to Pending and offline until an admin approves again. Returns true when that happened.
    /// </summary>
    public bool UpdateDetails(RiderDetails details, DateTimeOffset now)
    {
        var needsReview = Status == RiderVerificationStatus.Verified && ChangesIdentity(details);

        Apply(details, now);

        if (needsReview)
        {
            Status = RiderVerificationStatus.Pending;
            RejectionReason = null;
            SubmittedAtUtc = now;
            SetOffline();
        }

        return needsReview;
    }

    private void Apply(RiderDetails details, DateTimeOffset now)
    {
        VehicleType = details.VehicleType;
        PlateNumber = details.PlateNumber;
        LicenceNumber = details.LicenceNumber;
        LicenceExpiry = details.LicenceExpiry;
        City = details.City;
        CountryCode = details.CountryCode;
        UpdatedAtUtc = now;
    }

    private bool ChangesIdentity(RiderDetails d) =>
        d.VehicleType != VehicleType
        || d.PlateNumber != PlateNumber
        || d.LicenceNumber != LicenceNumber
        || d.LicenceExpiry != LicenceExpiry
        || d.City != City
        || d.CountryCode != CountryCode;

    public bool HasRoomFor(RiderDocumentType type) =>
        _documents.Count(d => d.Type == type) < RiderKycRules.MaxDocumentsOf(type);

    public RiderDocument AddDocument(RiderDocumentType type, string contentType, DateTimeOffset now)
    {
        if (!CanEditKyc) throw new InvalidOperationException($"Documents are locked while {Status}.");
        if (!HasRoomFor(type)) throw new InvalidOperationException($"Only one {type} document is allowed.");

        var document = RiderDocument.Create(Id, type, contentType, now);
        _documents.Add(document);
        UpdatedAtUtc = now;
        return document;
    }

    public RiderDocument? RemoveDocument(string documentId, DateTimeOffset now)
    {
        if (!CanEditKyc) throw new InvalidOperationException($"Documents are locked while {Status}.");

        var document = _documents.FirstOrDefault(d => d.Id == documentId);
        if (document is null) return null;

        _documents.Remove(document);
        UpdatedAtUtc = now;
        return document;
    }

    /// <summary>Required document types that have no upload yet.</summary>
    public IReadOnlyList<RiderDocumentType> MissingDocuments() =>
        RiderKycRules.Required.Where(type => _documents.All(d => d.Type != type)).ToList();

    public void SubmitForVerification(DateTimeOffset now, DateOnly today)
    {
        if (!CanEditKyc) throw new InvalidOperationException($"Cannot submit while {Status}.");
        if (MissingDocuments().Count > 0) throw new InvalidOperationException("Required documents are missing.");
        if (IsLicenceExpired(today)) throw new InvalidOperationException("The licence has expired.");

        Status = RiderVerificationStatus.Pending;
        RejectionReason = null;
        SubmittedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Verify(DateTimeOffset now)
    {
        if (!IsAwaitingReview) throw new InvalidOperationException($"Only a Pending profile can be verified, not {Status}.");

        Status = RiderVerificationStatus.Verified;
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Reject(string reason, DateTimeOffset now)
    {
        if (!CanReject) throw new InvalidOperationException($"Only a Pending or Verified profile can be rejected, not {Status}.");
        if (!IsValidRejectionReason(reason)) throw new ArgumentException("A rejection needs a reason.", nameof(reason));

        Status = RiderVerificationStatus.Rejected;
        RejectionReason = reason.Trim();
        SetOffline();
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void GoOnline(DateTimeOffset now, DateOnly today)
    {
        if (!CanGoOnline(today)) throw new InvalidOperationException("This rider is not allowed online.");

        var wasOnline = IsOnline;
        IsOnline = true;
        OnlineSinceUtc ??= now;
        // A fresh session may ping immediately, but repeating /online while already online must not reset the
        // ten-second ping window.
        if (!wasOnline) LastLocationPingAtUtc = null;
        UpdatedAtUtc = now;
    }

    public void GoOffline(DateTimeOffset now)
    {
        if (!IsOnline) return;

        SetOffline();
        UpdatedAtUtc = now;
    }

    private void SetOffline()
    {
        IsOnline = false;
        OnlineSinceUtc = null;
        LastLocationPingAtUtc = null;
    }

    public bool CanPingLocation(DateTimeOffset now) =>
        IsOnline && (LastLocationPingAtUtc is not { } last || now - last >= LocationPingInterval);

    public void RecordLocation(DateTimeOffset now)
    {
        if (!IsOnline) throw new InvalidOperationException("Location pings are only accepted while online.");

        LastLocationPingAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The rider deleted their account (T41b): offline, and no longer Verified, so no trip is ever offered again. The
    /// plate, licence and documents are identity records and stay until <see cref="PurgeIdentityRecords"/>.
    /// </summary>
    public void CloseForDeletedAccount(DateTimeOffset now)
    {
        SetOffline();
        Status = RiderVerificationStatus.Rejected;
        RejectionReason = "Account deleted";
        UpdatedAtUtc = now;
    }

    /// <summary>The identity records' retention period has ended; the caller deletes the document files it returns.</summary>
    public IReadOnlyList<RiderDocument> PurgeIdentityRecords(DateTimeOffset now)
    {
        PlateNumber = string.Empty;
        LicenceNumber = string.Empty;
        var removed = _documents.ToList();
        _documents.Clear();
        UpdatedAtUtc = now;
        return removed;
    }

    public static bool IsValidRejectionReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxRejectionReasonLength;
}

public enum RiderVerificationStatus
{
    Draft,
    Pending,
    Verified,
    Rejected
}

public enum VehicleType
{
    Motorcycle,
    Bicycle,
    Car
}

/// <summary>The editable vehicle and operating details, already trimmed. <see cref="Validate"/> lists what is wrong.</summary>
public sealed record RiderDetails(
    VehicleType VehicleType,
    string PlateNumber,
    string LicenceNumber,
    DateOnly LicenceExpiry,
    string City,
    string CountryCode)
{
    public const int MaxPlateNumberLength = 20;
    public const int MaxLicenceNumberLength = 40;
    public const int MaxCityLength = 200;

    public string? Validate(DateOnly today)
    {
        if (!Enum.IsDefined(VehicleType))
            return $"vehicleType must be one of {string.Join(", ", Enum.GetNames<VehicleType>())}.";
        if (PlateNumber.Length is 0 or > MaxPlateNumberLength)
            return $"plateNumber is required and at most {MaxPlateNumberLength} characters.";
        if (LicenceNumber.Length is 0 or > MaxLicenceNumberLength)
            return $"licenceNumber is required and at most {MaxLicenceNumberLength} characters.";
        if (LicenceExpiry == default)
            return "licenceExpiry is required (yyyy-MM-dd).";
        if (LicenceExpiry < today)
            return "licenceExpiry must be today or later.";
        if (City.Length is 0 or > MaxCityLength)
            return $"city is required and at most {MaxCityLength} characters.";
        if (CountryCode.Length != 2 || !CountryCode.All(char.IsAsciiLetterUpper))
            return "countryCode must be an ISO 3166-1 alpha-2 code such as NG or GB.";
        return null;
    }
}

internal static class Ids
{
    public static string New(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
}
