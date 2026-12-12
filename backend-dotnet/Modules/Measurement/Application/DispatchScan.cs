using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public sealed class DispatchScan(
    IScanRepository scans, IScanQuotaRepository quota, IObjectStorage storage, IScanWorkerClient worker, ScanTimeouts timeouts, TimeProvider clock)
{
    public async Task<Result<ScanDispatchedResponse>> HandleAsync(string userId, string scanId, CancellationToken ct = default)
    {
        var scan = await scans.FindOwnedAsync(scanId, userId, ct);
        if (scan is null) return Error.NotFound();
        if (scan.Status != ScanStatus.AwaitingUpload) return Error.Conflict($"Scan is already {scan.Status}.");

        if (!worker.IsConfigured)
            return Error.Unavailable("MODAL_SCAN_ENDPOINT is not configured.");
        if (!storage.IsConfigured)
            return Error.Unavailable("Cloudflare R2 storage is not configured.");

        scan.MarkProcessing(clock.GetUtcNow());
        if (!await scans.TrySaveChangesAsync(ct)) return Error.Conflict("Scan changed meanwhile. Try again.");

        var failedStatus = await worker.DispatchAsync(new ScanWorkRequest(
            scan.Id,
            scan.UserId,
            scan.HeightCm,
            scan.WeightKg,
            // The links last as long as the worker has to answer, so a slow worker start doesn't fail on expired photos.
            storage.CreatePresignedGetUrl(scan.FrontObjectKey, timeouts.ProcessingMinutes),
            storage.CreatePresignedGetUrl(scan.SideObjectKey, timeouts.ProcessingMinutes)), ct);

        if (failedStatus is not null)
        {
            // Reload so a scan already finalized by the callback cannot be overwritten back to Failed.
            var current = await scans.FindOwnedAsync(scanId, userId, ct);
            if (current is null || current.IsFinalized) return Error.UpstreamFailure($"Worker dispatch returned {failedStatus}");

            if (current.FailDispatch($"Worker dispatch returned {failedStatus}"))
            {
                // A failed scan doesn't count against the monthly allowance.
                (await quota.FindHeldForScanAsync(current.Id, ct))?.Release(clock.GetUtcNow());
                await scans.TrySaveChangesAsync(ct);
            }
            return Error.UpstreamFailure(current.ErrorMessage);
        }

        return new ScanDispatchedResponse(scan.Id, scan.Status);
    }
}
