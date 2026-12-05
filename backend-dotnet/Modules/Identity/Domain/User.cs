namespace TailorFit.Modules.Identity.Domain;

public sealed class User
{
    public const int MaxFullNameLength = 120;

    private User() { }

    public string Id { get; private set; } = $"USR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string Role { get; private set; } = Roles.Customer;

    /// <summary>E.164 format (for example +2348012345678), or null when the user has not added one.</summary>
    public string? PhoneNumber { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>Last sign-in or session refresh. Null for accounts that have not been active since T08a.</summary>
    public DateTimeOffset? LastActiveAtUtc { get; private set; }

    /// <summary>Set when the dormant-account alert was sent; cleared as soon as the user is active again.</summary>
    public DateTimeOffset? DormantAlertedAtUtc { get; private set; }

    public bool IsDormant => DormantAlertedAtUtc is not null;

    public void MarkActive(DateTimeOffset now)
    {
        LastActiveAtUtc = now;
        DormantAlertedAtUtc = null;
    }

    public void MarkDormant(DateTimeOffset now) => DormantAlertedAtUtc ??= now;

    public static User Create(string email, string fullName, string role, string? phoneNumber = null) => new()
    {
        Email = NormalizeEmail(email),
        FullName = fullName.Trim(),
        Role = role,
        PhoneNumber = phoneNumber
    };

    public void SetPasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void Rename(string fullName) => FullName = fullName.Trim();

    /// <summary>Sets an already-normalized E.164 number (see <see cref="Domain.PhoneNumber"/>), or clears it with null.</summary>
    public void ChangePhoneNumber(string? e164) => PhoneNumber = e164;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static bool IsValidFullName(string? fullName) =>
        !string.IsNullOrWhiteSpace(fullName) && fullName.Trim().Length <= MaxFullNameLength;
}
