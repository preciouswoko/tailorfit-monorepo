using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public sealed class DispatchScan(IScanRepository scans, IScanQuotaRepository quota, IObjectStorage storage, IScanWorkerClient worker, TimeProvider clock)
{
    public async Task<Result<ScanDispatchedResponse>> HandleAsync(string userId, string scanId, CancellationToken ct = default)
    {
        var scan = await scans.FindOwnedAsync(scanId, userId, ct);
        if (scan is null) return Error.NotFound();
        if (scan.Status != ScanStatus.AwaitingUpload) return Error.Conflict($"Scan is already {scan.Status}.");

        if (!worker.IsConfigured)
            return Error.Unavailable("MODAL_SCAN_ENDPOINT is not configured.");

        scan.MarkProcessing();
        await scans.SaveChangesAsync(ct);

        var failedStatus = await worker.DispatchAsync(new ScanWorkRequest(
            scan.Id,
            scan.UserId,
            scan.HeightCm,
            scan.WeightKg,
            storage.CreatePresignedGetUrl(scan.FrontObjectKey),
            storage.CreatePresignedGetUrl(scan.SideObjectKey)), ct);

        if (failedStatus is not null)
        {
            scan.FailDispatch($"Worker dispatch returned {failedStatus}");
            // A failed scan doesn't count against the monthly allowance.
            (await quota.FindHeldForScanAsync(scan.Id, ct))?.Release(clock.GetUtcNow());
            await scans.SaveChangesAsync(ct);
            return Error.UpstreamFailure(scan.ErrorMessage);
        }

        return new ScanDispatchedResponse(scan.Id, scan.Status);
    }
}
