namespace TailorFit.Modules.Identity.Contracts;

/// <summary>Public read access to user contact details for other modules.</summary>
public interface IUserDirectory
{
    Task<string?> GetEmailAsync(string userId, CancellationToken ct = default);

    /// <summary>The user's role (Customer, Tailor, Rider or Admin), or null when no such user exists.</summary>
    Task<string?> GetRoleAsync(string userId, CancellationToken ct = default);

    /// <summary>Emails of every user with the role, or of all users when <paramref name="role"/> is "All".</summary>
    Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default);
}
