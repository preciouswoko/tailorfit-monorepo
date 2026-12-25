using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public interface IScanRepository
{
    Task<ScanJob?> FindAsync(string scanId, CancellationToken ct = default);
    Task<ScanJob?> FindOwnedAsync(string scanId, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<ScanJob>> ListOwnedAsync(string userId, int limit, CancellationToken ct = default);
    Task<IReadOnlyList<ScanJob>> ListAllOwnedAsync(string userId, CancellationToken ct = default);

    /// <summary>Untracked, newest first: the owner's other completed scans saved to <paramref name="setId"/> since
    /// <paramref name="since"/> and measured with the same <paramref name="method"/>, for the consistency score.</summary>
    Task<IReadOnlyList<ScanJob>> ListEarlierCompletedForSetAsync(
        string userId, string setId, string excludeScanId, string? method, DateTimeOffset since, int limit, CancellationToken ct = default);

    /// <summary>Untracked, oldest first: scans processing since before <paramref name="processingBefore"/> and scans still
    /// awaiting upload that were created before <paramref name="uploadBefore"/>.</summary>
    Task<IReadOnlyList<ScanJob>> ListStaleAsync(
        DateTimeOffset processingBefore, DateTimeOffset uploadBefore, int limit, CancellationToken ct = default);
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

/// <summary>What the worker gets. It never learns whose scan it is (T41c).</summary>
public sealed record ScanWorkRequest(
    string ScanId,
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
