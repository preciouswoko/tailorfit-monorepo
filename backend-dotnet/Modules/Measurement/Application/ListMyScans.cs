using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>Lists the caller's scans, newest first, capped so the payload stays bounded.</summary>
public sealed class ListMyScans(IScanRepository scans)
{
    public const int MaxResults = 50;

    public async Task<IReadOnlyList<ScanResultResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var records = await scans.ListOwnedAsync(userId, MaxResults, ct);
        return records.Select(ScanResultMapper.ToResponse).ToList();
    }
}
