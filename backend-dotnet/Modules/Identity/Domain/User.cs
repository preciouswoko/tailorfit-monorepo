using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Identity.Domain;

public sealed class User
{
    public const int MaxFullNameLength = 120;
    public const int MaxJobTitleLength = 100;
    public const int MaxDepartmentLength = 80;
    public const int MaxProfilePhotoKeyLength = 256;

    public static readonly IReadOnlyDictionary<string, string> AllowedProfilePhotoContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = "jpg",
            ["image/png"] = "png",
            ["image/webp"] = "webp"
        };

    private User() { }

    public string Id { get; private set; } = $"USR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string Role { get; private set; } = Roles.Customer;

    /// <summary>E.164 format (for example +2348012345678), or null when the user has not added one.</summary>
    public string? PhoneNumber { get; private set; }

    /// <summary>Null for accounts created before gender was asked for, until the user adds it.</summary>
    public Gender? Gender { get; private set; }

    /// <summary>Optional role/title (used primarily for admin staff accounts).</summary>
    public string? JobTitle { get; private set; }

    /// <summary>Optional department or team name (used primarily for admin staff accounts).</summary>
    public string? Department { get; private set; }

    /// <summary>Private R2 object key for the user's profile picture, served via pre-signed URL.</summary>
    public string? ProfilePhotoObjectKey { get; private set; }

    /// <summary>Number of profile update operations recorded for this account.</summary>
    public int ProfileUpdateCount { get; private set; }

    /// <summary>Timestamp of the most recent profile edit or photo change.</summary>
    public DateTimeOffset? LastProfileUpdatedAtUtc { get; private set; }

    /// <summary>
    /// Comma-separated canonical RBAC permission keys for <see cref="Roles.Admin"/> accounts.
    /// Null on pre-RBAC legacy admin accounts implies full super_admin permissions.
    /// </summary>
    public string? AdminPermissions { get; private set; }

    /// <summary>Set when an admin staff account is deactivated; blocks sign-in and session refresh.</summary>
    public DateTimeOffset? SuspendedAtUtc { get; private set; }

    public bool IsSuspended => SuspendedAtUtc is not null;

    /// <summary>Prompted to pick a personal password after a temporary password is issued.</summary>
    public bool MustChangePassword { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>Last sign-in or session refresh. Null for accounts that have not been active since T08a.</summary>
    public DateTimeOffset? LastActiveAtUtc { get; private set; }

    /// <summary>Set when the dormant-account alert was sent; cleared as soon as the user is active again.</summary>
    public DateTimeOffset? DormantAlertedAtUtc { get; private set; }

    public bool IsDormant => DormantAlertedAtUtc is not null;

    /// <summary>When the user asked to delete their account; null when no deletion is pending.</summary>
    public DateTimeOffset? DeletionRequestedAtUtc { get; private set; }

    /// <summary>When the deletion sweep erases the account, unless the user cancels first.</summary>
    public DateTimeOffset? DeletionScheduledForUtc { get; private set; }

    /// <summary>When the account was erased. Its personal details are gone; the row stays so retained records keep a reference.</summary>
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    /// <summary>When the records kept after deletion (identity checks, guarantors, payout accounts) were purged.</summary>
    public DateTimeOffset? RetainedRecordsPurgedAtUtc { get; private set; }

    public bool IsDeleted => DeletedAtUtc is not null;
    public bool IsDeletionPending => DeletionScheduledForUtc is not null && DeletedAtUtc is null;

    /// <summary>The name every erased account shows from now on.</summary>
    public const string DeletedName = "Deleted user";

    /// <summary>Schedules deletion after the cooling-off period. Asking again keeps the first date.</summary>
    public void RequestDeletion(DateTimeOffset now, TimeSpan coolingOff)
    {
        if (IsDeleted || IsDeletionPending) return;
        DeletionRequestedAtUtc = now;
        DeletionScheduledForUtc = now + coolingOff;
    }

    public void CancelDeletion()
    {
        if (IsDeleted) return;
        DeletionRequestedAtUtc = null;
        DeletionScheduledForUtc = null;
    }

    /// <summary>
    /// Erases the account's personal details. The email becomes a unique address on the reserved .invalid domain, so the
    /// real address can sign up again and nothing is ever sent to it; <paramref name="unusablePasswordHash"/> is the hash of
    /// a random secret nobody knows, so the account can never be signed in to.
    /// </summary>
    public void Erase(DateTimeOffset now, string unusablePasswordHash)
    {
        if (IsDeleted) return;
        Email = DeletedEmailFor(Id);
        FullName = DeletedName;
        PhoneNumber = null;
        Gender = null;
        JobTitle = null;
        Department = null;
        ProfilePhotoObjectKey = null;
        ProfileUpdateCount = 0;
        LastProfileUpdatedAtUtc = null;
        AdminPermissions = null;
        PasswordHash = unusablePasswordHash;
        DormantAlertedAtUtc = null;
        DeletionScheduledForUtc = null;
        DeletedAtUtc = now;
    }

    public void MarkRetainedRecordsPurged(DateTimeOffset now) => RetainedRecordsPurgedAtUtc ??= now;

    public static string DeletedEmailFor(string userId) => $"deleted-{userId.ToLowerInvariant()}@deleted.tailorfit.invalid";

    public void MarkActive(DateTimeOffset now)
    {
        LastActiveAtUtc = now;
        DormantAlertedAtUtc = null;
    }

    public void MarkDormant(DateTimeOffset now) => DormantAlertedAtUtc ??= now;

    public static User Create(string email, string fullName, string role, string? phoneNumber = null, Gender? gender = null) => new()
    {
        Email = NormalizeEmail(email),
        FullName = fullName.Trim(),
        Role = role,
        PhoneNumber = phoneNumber,
        Gender = gender
    };

    public void SetPasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void Rename(string fullName) => FullName = fullName.Trim();

    /// <summary>Sets an already-normalized E.164 number (see <see cref="Domain.PhoneNumber"/>), or clears it with null.</summary>
    public void ChangePhoneNumber(string? e164) => PhoneNumber = e164;

    public void ChangeGender(Gender? gender) => Gender = gender;

    public void ChangeJobTitle(string? jobTitle) =>
        JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim();

    public void ChangeDepartment(string? department) =>
        Department = string.IsNullOrWhiteSpace(department) ? null : department.Trim();

    public void SetProfilePhoto(string? objectKey) => ProfilePhotoObjectKey = objectKey;

    public void RecordProfileUpdate(DateTimeOffset now)
    {
        ProfileUpdateCount++;
        LastProfileUpdatedAtUtc = now;
    }

    public void SetAdminPermissions(string? storedPermissions) => AdminPermissions = storedPermissions;

    public void Suspend(DateTimeOffset now) => SuspendedAtUtc ??= now;

    public void Reactivate() => SuspendedAtUtc = null;

    public void RequirePasswordChange() => MustChangePassword = true;

    public void ClearPasswordChangeRequirement() => MustChangePassword = false;

    public static bool IsValidJobTitle(string? jobTitle) =>
        string.IsNullOrWhiteSpace(jobTitle) || jobTitle.Trim().Length <= MaxJobTitleLength;

    public static bool IsValidDepartment(string? department) =>
        string.IsNullOrWhiteSpace(department) || department.Trim().Length <= MaxDepartmentLength;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool IsValidFullName(string? fullName) =>
        !string.IsNullOrWhiteSpace(fullName) && fullName.Trim().Length <= MaxFullNameLength;
}
