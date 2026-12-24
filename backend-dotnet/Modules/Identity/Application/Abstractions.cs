using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public interface IUserRepository
{
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default);
    Task<bool> PhoneExistsAsync(string e164, string? exceptUserId = null, CancellationToken ct = default);
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task<User?> FindByPhoneAsync(string e164, CancellationToken ct = default);
    Task<User?> FindByIdAsync(string userId, CancellationToken ct = default);

    /// <summary>The admin directory page: optional role, optional contains match on email, full name or phone.</summary>
    Task<(IReadOnlyList<User> Items, int Total)> SearchAsync(
        string? role, string? search, PageRequest page, CancellationToken ct = default);

    Task<IReadOnlyList<User>> ListByRoleAsync(string role, CancellationToken ct = default);

    Task AddAsync(User user, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IRefreshTokenRepository
{
    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default);
    Task<IReadOnlyList<RefreshToken>> ListActiveInFamilyAsync(string familyId, CancellationToken ct = default);
    Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(string userId, CancellationToken ct = default);
    Task RevokeFamilyAsync(string familyId, DateTimeOffset now, CancellationToken ct = default);
    Task RevokeAllForUserAsync(string userId, DateTimeOffset now, CancellationToken ct = default);
    Task RevokeForUserDeviceAsync(string userId, string deviceKey, DateTimeOffset now, CancellationToken ct = default);
    void Add(RefreshToken token);
    Task SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Saves, or returns false if another request changed the same token first (two refreshes racing).</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface IPasswordResetTokenRepository
{
    Task<PasswordResetToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default);
    Task<IReadOnlyList<PasswordResetToken>> ListUnusedForUserAsync(string userId, CancellationToken ct = default);
    void Add(PasswordResetToken token);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IConsentRepository
{
    Task<IReadOnlyList<ConsentRecord>> ListActiveAsync(string userId, CancellationToken ct = default);
    void Add(ConsentRecord record);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IProfileChangeLogRepository
{
    void AddRange(IEnumerable<ProfileChangeLog> entries);
    Task<IReadOnlyList<ProfileChangeLog>> ListForUserAsync(string userId, int limit = 100, CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAtUtc);

public interface IAccessTokenIssuer
{
    AccessToken Issue(User user);
}

/// <summary>Where the emailed reset link points, e.g. https://app.tailorfit.example/reset-password.</summary>
public sealed record PasswordResetOptions(string? LinkBaseUrl);
