using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public sealed class CreateScan(IScanRepository scans, IObjectStorage storage)
{
    private const string PhotoContentType = "image/jpeg";

    public async Task<Result<CreateScanResponse>> HandleAsync(string userId, CreateScanRequest request, CancellationToken ct = default)
    {
        if (!ScanJob.IsValidHeight(request.HeightCm))
            return Error.Validation("HeightCm must be between 100 and 250.");

        if (!storage.IsConfigured)
            return Error.Unavailable("Cloudflare R2 storage is not configured.");

        var scan = ScanJob.Start(userId, request.HeightCm, request.WeightKg);
        scans.Add(scan);
        await scans.SaveChangesAsync(ct);

        return new CreateScanResponse(
            scan.Id,
            storage.CreatePresignedPutUrl(scan.FrontObjectKey, PhotoContentType),
            storage.CreatePresignedPutUrl(scan.SideObjectKey, PhotoContentType),
            scan.Status);
    }
}
