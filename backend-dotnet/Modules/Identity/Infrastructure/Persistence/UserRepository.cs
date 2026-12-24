using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserRepository(TailorFitDbContext db) : IUserRepository, IUserDirectory
{
    private DbSet<User> Users => db.Set<User>();

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
        Users.AnyAsync(u => u.Email == normalizedEmail, ct);

    public Task<bool> PhoneExistsAsync(string e164, string? exceptUserId = null, CancellationToken ct = default) =>
        Users.AnyAsync(u => u.PhoneNumber == e164 && u.Id != exceptUserId, ct);

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

    public Task<User?> FindByPhoneAsync(string e164, CancellationToken ct = default) =>
        Users.FirstOrDefaultAsync(u => u.PhoneNumber == e164, ct);

    public Task<User?> FindByIdAsync(string userId, CancellationToken ct = default) =>
        Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

    public async Task<(IReadOnlyList<User> Items, int Total)> SearchAsync(
        string? role, string? search, PageRequest page, CancellationToken ct = default)
    {
        var query = Users.AsNoTracking();
        if (role is not null) query = query.Where(u => u.Role == role);

        if (search is not null)
        {
            var term = search.ToLowerInvariant();
            query = query.Where(u =>
                u.Email.ToLower().Contains(term)
                || u.FullName.ToLower().Contains(term)
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .ThenBy(u => u.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<IReadOnlyList<User>> ListByRoleAsync(string role, CancellationToken ct = default) =>
        await Users
            .Where(u => u.Role == role && u.DeletedAtUtc == null)
            .OrderBy(u => u.CreatedAtUtc)
            .ThenBy(u => u.Id)
            .ToListAsync(ct);

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        Users.Add(user);
        await db.SaveChangesAsync(ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public Task<string?> GetEmailAsync(string userId, CancellationToken ct = default) =>
        Users.AsNoTracking().Where(u => u.Id == userId && u.DeletedAtUtc == null).Select(u => u.Email).FirstOrDefaultAsync(ct);

    public Task<UserContact?> GetContactAsync(string userId, CancellationToken ct = default) =>
        Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new UserContact(u.Id, u.Email, u.FullName, u.Role, u.PhoneNumber, u.Gender == null ? null : u.Gender.ToString()))
            .FirstOrDefaultAsync(ct);

    public Task<string?> GetRoleAsync(string userId, CancellationToken ct = default) =>
        Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Role).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<UserContact>> GetContactsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default)
    {
        if (userIds.Count == 0) return [];
        return await Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new UserContact(u.Id, u.Email, u.FullName, u.Role, u.PhoneNumber, u.Gender == null ? null : u.Gender.ToString()))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> SearchUserIdsAsync(string term, int limit, CancellationToken ct = default)
    {
        var lowered = term.Trim().ToLowerInvariant();
        if (lowered.Length == 0) return [];
        return await Users.AsNoTracking()
            .Where(u => u.Email.ToLower().Contains(lowered)
                || u.FullName.ToLower().Contains(lowered)
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(lowered)))
            .OrderBy(u => u.Id)
            .Take(limit)
            .Select(u => u.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default)
    {
        var query = Users.AsNoTracking().Where(u => u.DeletedAtUtc == null);
        if (!role.Equals("All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(u => u.Role.ToLower() == role.ToLower());

        return await query.Select(u => u.Email).ToListAsync(ct);
    }

    public async Task<UserRoleCounts> CountByRoleAsync(CancellationToken ct = default)
    {
        var counts = await Users.AsNoTracking()
            .Where(u => u.DeletedAtUtc == null)
            .GroupBy(u => u.Role)
            .Select(group => new { Role = group.Key, Count = group.Count() })
            .ToListAsync(ct);

        int CountFor(string role) =>
            counts.FirstOrDefault(c => c.Role.Equals(role, StringComparison.OrdinalIgnoreCase))?.Count ?? 0;

        return new UserRoleCounts(
            CountFor(Roles.Customer),
            CountFor(Roles.Tailor),
            CountFor(Roles.Rider),
            CountFor(Roles.Admin));
    }
}

internal sealed class RefreshTokenRepository(TailorFitDbContext db) : IRefreshTokenRepository
{
    private DbSet<RefreshToken> Tokens => db.Set<RefreshToken>();

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default) =>
        Tokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task<IReadOnlyList<RefreshToken>> ListActiveInFamilyAsync(string familyId, CancellationToken ct = default) =>
        await Tokens.Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null).ToListAsync(ct);

    public async Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(string userId, CancellationToken ct = default) =>
        await Tokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct);

    public Task RevokeFamilyAsync(string familyId, DateTimeOffset now, CancellationToken ct = default) =>
        Tokens.Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);

    public Task RevokeAllForUserAsync(string userId, DateTimeOffset now, CancellationToken ct = default) =>
        Tokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);

    public Task RevokeForUserDeviceAsync(string userId, string deviceKey, DateTimeOffset now, CancellationToken ct = default) =>
        Tokens.Where(t => t.UserId == userId && t.DeviceKey == deviceKey && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);

    public void Add(RefreshToken token) => Tokens.Add(token);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

internal sealed class PasswordResetTokenRepository(TailorFitDbContext db) : IPasswordResetTokenRepository
{
    private DbSet<PasswordResetToken> Tokens => db.Set<PasswordResetToken>();

    public Task<PasswordResetToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default) =>
        Tokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    public async Task<IReadOnlyList<PasswordResetToken>> ListUnusedForUserAsync(string userId, CancellationToken ct = default) =>
        await Tokens.Where(t => t.UserId == userId && t.UsedAtUtc == null).ToListAsync(ct);

    public void Add(PasswordResetToken token) => Tokens.Add(token);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class ConsentRepository(TailorFitDbContext db) : IConsentRepository
{
    private DbSet<ConsentRecord> Records => db.Set<ConsentRecord>();

    public async Task<IReadOnlyList<ConsentRecord>> ListActiveAsync(string userId, CancellationToken ct = default) =>
        await Records.Where(c => c.UserId == userId && c.WithdrawnAtUtc == null)
            .OrderBy(c => c.GrantedAtUtc)
            .ToListAsync(ct);

    public void Add(ConsentRecord record) => Records.Add(record);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class ProfileChangeLogRepository(TailorFitDbContext db) : IProfileChangeLogRepository
{
    private DbSet<ProfileChangeLog> Logs => db.Set<ProfileChangeLog>();

    public void AddRange(IEnumerable<ProfileChangeLog> entries) => Logs.AddRange(entries);

    public async Task<IReadOnlyList<ProfileChangeLog>> ListForUserAsync(string userId, int limit = 100, CancellationToken ct = default) =>
        await Logs.AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.ChangedAtUtc)
            .ThenByDescending(c => c.Id)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync(ct);
}
