using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>
/// Erases the caller's body-scan data (NDPA right to erasure): front/side photos in object storage
/// and the corresponding <c>ScanJobs</c> rows. Photos are deleted first, so a storage failure leaves
/// the rows intact and the user can retry without the API claiming data was erased.
/// </summary>
public sealed class DeleteMyScanData(
    IScanRepository scans,
    IObjectStorage storage,
    ILogger<DeleteMyScanData> logger)
{
    public async Task<Result<ScanDataDeletedResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        if (!storage.IsConfigured)
            return Error.Unavailable("Photo storage is not configured.");

        var owned = await scans.ListAllOwnedAsync(userId, ct);
        var photoKeys = owned
            .SelectMany(scan => new[] { scan.FrontObjectKey, scan.SideObjectKey })
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToArray();

        var deletedPhotos = 0;
        if (photoKeys.Length > 0)
            deletedPhotos = await storage.DeleteObjectsAsync(photoKeys, ct);

        if (owned.Count > 0)
        {
            scans.RemoveRange(owned);
            await scans.SaveChangesAsync(ct);
        }

        logger.LogInformation(
            "Deleted scan data for user {UserId}: {DeletedScans} scans, {DeletedPhotos} photos",
            userId,
            owned.Count,
            deletedPhotos);

        return new ScanDataDeletedResponse(owned.Count, deletedPhotos);
    }
}
