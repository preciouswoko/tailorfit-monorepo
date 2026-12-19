using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Compliance.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). Guarantors and next of kin are due-diligence records: kept for 2 years after deletion in
/// case of fraud or an investigation, then deleted. Blacklist entries are kept separately for fraud prevention and are
/// not tied to the account.
/// </summary>
internal sealed class ComplianceAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;

    public async Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.Set<Guarantor>().Where(g => g.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<NextOfKin>().Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
