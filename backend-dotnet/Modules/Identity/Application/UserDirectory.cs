using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// The admin user directory: filter by role and search email, name or phone. Nothing here changes a user; the
/// directory is read-only so admins can find an account without touching it.
/// </summary>
public sealed class ListUsers(IUserRepository users, IObjectStorage? storage = null)
{
    public async Task<Result<PagedResponse<AdminUserSummary>>> HandleAsync(
        string? role, string? search, PageRequest page, CancellationToken ct = default)
    {
        string? canonicalRole = null;
        if (!string.IsNullOrWhiteSpace(role) && !role.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            canonicalRole = Roles.MatchRole(role);
            if (canonicalRole is null)
                return Error.Validation($"role must be one of {string.Join(", ", Roles.All)}, or All.");
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var (items, total) = await users.SearchAsync(canonicalRole, term, page, ct);

        return new PagedResponse<AdminUserSummary>(
            items.Select(u => new AdminUserSummary(
                u.Id,
                u.Email,
                u.FullName,
                u.Role,
                u.PhoneNumber,
                u.CreatedAtUtc,
                ProfileMapper.PhotoUrl(u.ProfilePhotoObjectKey, storage),
                u.ProfileUpdateCount,
                u.LastProfileUpdatedAtUtc,
                u.Gender?.ToString())).ToList(),
            page.Page, page.PageSize, total);
    }
}

/// <summary>One account with the terms it accepted and profile change history, for the directory detail panel.</summary>
public sealed class GetAdminUser(
    IUserRepository users,
    ITermsAcceptanceRepository acceptances,
    IProfileChangeLogRepository? changeLogs = null,
    IObjectStorage? storage = null)
{
    public async Task<Result<AdminUserDetail>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        var terms = await acceptances.ListForUserAsync(user.Id, ct);
        var changes = changeLogs is null
            ? Array.Empty<ProfileChangeLog>()
            : await changeLogs.ListForUserAsync(user.Id, 100, ct);

        return new AdminUserDetail(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.PhoneNumber,
            user.CreatedAtUtc,
            terms.OrderByDescending(t => t.AcceptedAtUtc)
                .Select(t => new AcceptedTermsResponse(t.Kind, t.Version, t.AcceptedAtUtc))
                .ToList(),
            ProfileMapper.PhotoUrl(user.ProfilePhotoObjectKey, storage),
            user.ProfileUpdateCount,
            user.LastProfileUpdatedAtUtc,
            changes.Select(c => new AdminProfileChangeResponse(
                c.Id, c.FieldName, c.OldValue, c.NewValue, c.ChangedByUserId, c.ChangedAtUtc)).ToList(),
            user.Gender?.ToString());
    }
}
