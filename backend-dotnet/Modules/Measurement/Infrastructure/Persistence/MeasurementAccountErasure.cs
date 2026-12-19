using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b): body scans (with any photos still stored), measurement sets with every version, and
/// retake reminders all go. Orders that used a version keep working: they show no measurements once it is gone.
/// Scan allowance uses and grants stay, because they hold nothing but the account id and count paid scans.
/// </summary>
internal sealed class MeasurementAccountErasure(TailorFitDbContext db, IObjectStorage storage) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var photos = await db.Set<ScanJob>().AsNoTracking()
            .Where(s => s.UserId == userId && s.PhotosDeletedAtUtc == null)
            .Select(s => new { s.FrontObjectKey, s.SideObjectKey })
            .ToListAsync(ct);
        if (photos.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(photos.SelectMany(p => new[] { p.FrontObjectKey, p.SideObjectKey }).ToList(), ct);

        await db.Set<ScanJob>().Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<MeasurementSet>().Where(s => s.OwnerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<MeasurementReminder>().Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
