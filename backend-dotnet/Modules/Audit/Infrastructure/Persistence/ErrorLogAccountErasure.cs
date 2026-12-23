using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Domain;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Audit.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b): removes error log entries about the user, including failed sign-ins that only carry the
/// email address. Runs before Identity anonymises the account, while the address can still be looked up.
/// </summary>
internal sealed class ErrorLogAccountErasure(TailorFitDbContext db, IUserDirectory users) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var email = (await users.GetEmailAsync(userId, ct))?.ToLowerInvariant();
        await db.Set<SystemErrorLog>()
            .Where(e => e.UserId == userId || (email != null && e.UserEmail != null && e.UserEmail.ToLower() == email))
            .ExecuteDeleteAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
