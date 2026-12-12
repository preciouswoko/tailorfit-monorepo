using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public interface IScanRepository
{
    Task<ScanJob?> FindAsync(string scanId, CancellationToken ct = default);
    Task<ScanJob?> FindOwnedAsync(string scanId, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<ScanJob>> ListOwnedAsync(string userId, int limit, CancellationToken ct = default);
    Task<IReadOnlyList<ScanJob>> ListAllOwnedAsync(string userId, CancellationToken ct = default);
    void Add(ScanJob scan);
    void RemoveRange(IEnumerable<ScanJob> scans);
    Task SaveChangesAsync(CancellationToken ct = default);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Sends a scan to the processing worker (Modal).</summary>
public interface IScanWorkerClient
{
    bool IsConfigured { get; }

    /// <summary>Returns null on success, or the worker's HTTP status code on failure.</summary>
    Task<int?> DispatchAsync(ScanWorkRequest request, CancellationToken ct = default);
}

public sealed record ScanWorkRequest(
    string ScanId,
    string UserId,
    double HeightCm,
    double? WeightKg,
    string FrontImageUrl,
    string SideImageUrl);

/// <summary>Verifies the worker's signed callback. Fails closed when no secret is configured.</summary>
public interface IWebhookSignatureVerifier
{
    bool IsConfigured { get; }
    bool Verify(string? timestamp, string? signature, string rawBody);
}
