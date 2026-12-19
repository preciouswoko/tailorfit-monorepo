using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b) for tailors. The profile is closed and stripped of contact details, portfolio photos go and
/// every design is archived, so nothing is shown to customers again. Designs and their photos stay so past orders
/// still show what was made. KYC documents are identity records: kept for 2 years after deletion, then purged.
/// </summary>
internal sealed class TailorAccountErasure(TailorFitDbContext db, IObjectStorage storage) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var profile = await db.Set<TailorProfile>().Include(p => p.Photos).FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return;

        var photos = profile.CloseForDeletedAccount(now);
        if (photos.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(photos.Select(p => p.ObjectKey).ToList(), ct);

        var designs = await db.Set<Design>()
            .Where(d => d.TailorProfileId == profile.Id && d.Status != DesignStatus.Archived)
            .ToListAsync(ct);
        foreach (var design in designs) design.Archive(now);

        await db.SaveChangesAsync(ct);
    }

    public async Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var profile = await db.Set<TailorProfile>().Include(p => p.KycDocuments).FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is null) return;

        var documents = profile.PurgeKycDocuments(now);
        if (documents.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(documents.Select(d => d.ObjectKey).ToList(), ct);
        await db.SaveChangesAsync(ct);
    }
}
