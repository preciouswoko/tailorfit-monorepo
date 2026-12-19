using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b) for riders: taken offline, out of the live location index and closed. The plate, licence
/// and KYC documents are identity records: kept for 2 years after deletion, then purged.
/// </summary>
internal sealed class RiderAccountErasure(TailorFitDbContext db, IObjectStorage storage, IRiderLocations locations) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var profile = await db.Set<RiderProfile>().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return;

        profile.CloseForDeletedAccount(now);
        await db.SaveChangesAsync(ct);
        if (locations.IsAvailable) await locations.RemoveAsync(profile.Id, ct);
    }

    public async Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var profile = await db.Set<RiderProfile>().Include(p => p.Documents).FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return;

        var documents = profile.PurgeIdentityRecords(now);
        if (documents.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(documents.Select(d => d.ObjectKey).ToList(), ct);
        await db.SaveChangesAsync(ct);
    }
}
