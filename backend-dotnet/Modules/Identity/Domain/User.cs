namespace TailorFit.Modules.Identity.Domain;

public sealed class User
{
    private User() { }

    public string Id { get; private set; } = $"USR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string Role { get; private set; } = Roles.Customer;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static User Create(string email, string fullName, string role) => new()
    {
        Email = NormalizeEmail(email),
        FullName = fullName.Trim(),
        Role = role
    };

    public void SetPasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
