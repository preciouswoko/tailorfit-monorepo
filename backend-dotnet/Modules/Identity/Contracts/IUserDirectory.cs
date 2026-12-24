namespace TailorFit.Modules.Identity.Contracts;

/// <summary>Number of accounts in each role, used by admin dashboards.</summary>
public sealed record UserRoleCounts(int Customer, int Tailor, int Rider, int Admin);

/// <summary>Who a user is, for modules that show or check user details.</summary>
public sealed record UserContact(string UserId, string Email, string FullName, string Role, string? PhoneNumber, string? Gender = null);

/// <summary>Public read access to user contact details for other modules.</summary>
public interface IUserDirectory
{
    Task<string?> GetEmailAsync(string userId, CancellationToken ct = default);

    /// <summary>The user's email, name, role and phone number, or null when no such user exists.</summary>
    Task<UserContact?> GetContactAsync(string userId, CancellationToken ct = default);

    /// <summary>The user's role (Customer, Tailor, Rider or Admin), or null when no such user exists.</summary>
    Task<string?> GetRoleAsync(string userId, CancellationToken ct = default);

    /// <summary>Emails of every user with the role, or of all users when <paramref name="role"/> is "All".</summary>
    Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default);

    /// <summary>Counts of users in each role.</summary>
    Task<UserRoleCounts> CountByRoleAsync(CancellationToken ct = default);

    /// <summary>Contact details for these users, for admin screens. Unknown ids are left out.</summary>
    Task<IReadOnlyList<UserContact>> GetContactsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default);

    /// <summary>
    /// Ids of up to <paramref name="limit"/> users whose email, name or phone number contains <paramref name="term"/>
    /// (case-insensitive), so admin searches can find a person's orders or tickets.
    /// </summary>
    Task<IReadOnlyList<string>> SearchUserIdsAsync(string term, int limit, CancellationToken ct = default);
}
