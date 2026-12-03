using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>Reads one scan, but only for its owner. A missing scan and someone else's scan look identical (404).</summary>
public sealed class GetScan(IScanRepository scans)
{
    public async Task<Result<ScanResultResponse>> HandleAsync(string userId, string scanId, CancellationToken ct = default)
    {
        var scan = await scans.FindOwnedAsync(scanId, userId, ct);
        if (scan is null) return Error.NotFound();

        return ScanResultMapper.ToResponse(scan);
    }
}
