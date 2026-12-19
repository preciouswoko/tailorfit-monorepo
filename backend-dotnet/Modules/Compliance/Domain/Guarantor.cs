namespace TailorFit.Modules.Compliance.Domain;

public enum GuarantorStatus
{
    Pending,
    Verified,
    Rejected
}

public enum GuarantorIdType
{
    NIN,
    Passport,
    DriversLicence,
    VotersCard
}

/// <summary>The details a user gives for a guarantor, already checked by <see cref="Guarantor.Validate"/>.</summary>
public sealed record GuarantorDetails(
    string FullName,
    string PhoneNumber,
    string? Email,
    string Address,
    string Occupation,
    string Relationship,
    GuarantorIdType IdType,
    string IdNumber);

/// <summary>
/// Someone who vouches for a user. An admin investigates each one (contact, ID and address) and records the outcome.
/// A user has at most <see cref="MaxPerUser"/>, each in its own slot. Riders need at least one Verified guarantor to go
/// online. A Verified guarantor can't be changed or removed by the user; a Pending or Rejected one can, and any change
/// sends it back to Pending. Removing keeps the record (with <see cref="RemovedAtUtc"/>) for investigations.
/// </summary>
public sealed class Guarantor
{
    public const int MaxPerUser = 2;
    public const int MaxNotesLength = 2000;
    public const int MaxReasonLength = 500;

    private Guarantor() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;

    /// <summary>1 or <see cref="MaxPerUser"/>. Unique per user among guarantors not removed, so racing adds can't exceed the limit.</summary>
    public int Slot { get; private set; }

    public string FullName { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string Address { get; private set; } = string.Empty;
    public string Occupation { get; private set; } = string.Empty;
    public string Relationship { get; private set; } = string.Empty;
    public GuarantorIdType IdType { get; private set; }
    public string IdNumber { get; private set; } = string.Empty;

    public GuarantorStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    public bool ContactChecked { get; private set; }
    public bool IdChecked { get; private set; }
    public bool AddressChecked { get; private set; }
    public string? InvestigationNotes { get; private set; }
    public string? RejectionReason { get; private set; }
    public string? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAtUtc { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }

    public bool IsEditableByUser => Status != GuarantorStatus.Verified && RemovedAtUtc is null;
    public bool CanReject => Status is GuarantorStatus.Pending or GuarantorStatus.Verified;

    /// <summary>Normalized details, or the error to show.</summary>
    public static (GuarantorDetails? Details, string? Error) Validate(
        string? fullName, string? phoneNumber, string? email, string? address, string? occupation,
        string? relationship, string? idType, string? idNumber)
    {
        if (!ComplianceValues.Text(fullName, ComplianceValues.MaxNameLength))
            return (null, $"fullName is required (max {ComplianceValues.MaxNameLength} characters).");
        var phone = ComplianceValues.Phone(phoneNumber);
        if (phone is null)
            return (null, "phoneNumber must include the country code, for example +2348012345678.");
        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            normalizedEmail = ComplianceValues.Email(email);
            if (normalizedEmail is null) return (null, "email is not a valid email address.");
        }
        if (!ComplianceValues.Text(address, ComplianceValues.MaxAddressLength))
            return (null, $"address is required (max {ComplianceValues.MaxAddressLength} characters).");
        if (!ComplianceValues.Text(occupation, ComplianceValues.MaxOccupationLength))
            return (null, $"occupation is required (max {ComplianceValues.MaxOccupationLength} characters).");
        if (!ComplianceValues.Text(relationship, ComplianceValues.MaxRelationshipLength))
            return (null, $"relationship is required (max {ComplianceValues.MaxRelationshipLength} characters).");
        var type = Enum.GetValues<GuarantorIdType>()
            .Select(t => (GuarantorIdType?)t)
            .FirstOrDefault(t => string.Equals(t.ToString(), idType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (type is null)
            return (null, $"idType must be one of {string.Join(", ", Enum.GetNames<GuarantorIdType>())}.");
        var id = ComplianceValues.IdNumber(idNumber);
        if (id is null)
            return (null, $"idNumber must be 4 to {ComplianceValues.MaxIdNumberLength} letters or digits.");

        return (new GuarantorDetails(
            fullName!.Trim(), phone, normalizedEmail, address!.Trim(), occupation!.Trim(), relationship!.Trim(), type.Value, id), null);
    }

    public static Guarantor Add(string userId, int slot, GuarantorDetails details, DateTimeOffset now)
    {
        var guarantor = new Guarantor { UserId = userId, Slot = slot, CreatedAtUtc = now };
        guarantor.Apply(details, now);
        return guarantor;
    }

    /// <summary>Only when <see cref="IsEditableByUser"/>. Starts a fresh investigation.</summary>
    public void Change(GuarantorDetails details, DateTimeOffset now) => Apply(details, now);

    /// <summary>Only when <see cref="IsEditableByUser"/>. Frees the slot but keeps the record.</summary>
    public void Remove(DateTimeOffset now) => RemovedAtUtc ??= now;

    public static bool IsValidNotes(string? notes) => notes is null || notes.Length <= MaxNotesLength;

    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    /// <summary>Only when Pending, and only once contact, ID and address are all checked.</summary>
    public void Verify(string adminUserId, string? notes, DateTimeOffset now)
    {
        Status = GuarantorStatus.Verified;
        ContactChecked = IdChecked = AddressChecked = true;
        InvestigationNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        RejectionReason = null;
        DecidedBy = adminUserId;
        DecidedAtUtc = now;
    }

    /// <summary>When Pending (reject) or Verified (revoke). The reason is shown to the user; notes stay with admins.</summary>
    public void Reject(string adminUserId, string reason, string? notes, DateTimeOffset now)
    {
        Status = GuarantorStatus.Rejected;
        ContactChecked = IdChecked = AddressChecked = false;
        RejectionReason = reason.Trim();
        InvestigationNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        DecidedBy = adminUserId;
        DecidedAtUtc = now;
    }

    private void Apply(GuarantorDetails details, DateTimeOffset now)
    {
        FullName = details.FullName;
        PhoneNumber = details.PhoneNumber;
        Email = details.Email;
        Address = details.Address;
        Occupation = details.Occupation;
        Relationship = details.Relationship;
        IdType = details.IdType;
        IdNumber = details.IdNumber;

        Status = GuarantorStatus.Pending;
        SubmittedAtUtc = now;
        ContactChecked = IdChecked = AddressChecked = false;
        InvestigationNotes = null;
        RejectionReason = null;
        DecidedBy = null;
        DecidedAtUtc = null;
    }
}
