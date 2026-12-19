using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>A finished scan's photo keys in storage.</summary>
public sealed record ScanPhotos(string ScanId, string FrontObjectKey, string SideObjectKey);

public interface IScanPhotoRetentionStore
{
    /// <summary>Untracked, oldest first: Completed or Failed scans whose photos have not been deleted yet.</summary>
    Task<IReadOnlyList<ScanPhotos>> ListFinishedWithPhotosAsync(int limit, CancellationToken ct = default);

    Task MarkPhotosDeletedAsync(IReadOnlyCollection<string> scanIds, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>
/// Deletes the raw front and side photos of every finished scan (NDPA data policy item 2, T41). Only the numbers are
/// kept. A Completed scan no longer needs them: the measurements and consistency score are already saved. A Failed scan
/// is retaken with new photos. Runs every few minutes with the stale-scan sweep, so photos live minutes, not the 24
/// hours the R2 lifecycle rule allows as a backstop. Photos are deleted before the scan is marked, so a storage failure
/// is retried on the next run.
/// </summary>
public sealed class ScanPhotoRetentionSweep(IScanPhotoRetentionStore store, IObjectStorage storage)
{
    public const int BatchSize = 100;
    public const int MaxPasses = 20;

    /// <summary>Deletes the photos of finished scans in batches and returns how many scans it cleared.</summary>
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        if (!storage.IsConfigured) return 0;

        var cleared = 0;
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var batch = await store.ListFinishedWithPhotosAsync(BatchSize, ct);
            if (batch.Count == 0) break;

            var keys = batch.SelectMany(s => new[] { s.FrontObjectKey, s.SideObjectKey })
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToList();
            if (keys.Count > 0) await storage.DeleteObjectsAsync(keys, ct);
            await store.MarkPhotosDeletedAsync(batch.Select(s => s.ScanId).ToList(), now, ct);
            cleared += batch.Count;

            if (batch.Count < BatchSize) break;
        }
        return cleared;
    }
}
