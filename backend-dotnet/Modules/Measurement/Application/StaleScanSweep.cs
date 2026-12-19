using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>
/// How long a scan may wait. SCAN_PROCESSING_TIMEOUT_MINUTES (default 20) is how long the worker has to call back, and how
/// long the photo links it gets stay valid. SCAN_UPLOAD_TIMEOUT_MINUTES (default 60) is how long a new scan may wait for its
/// photos; the upload links themselves expire after 15 minutes.
/// </summary>
public sealed record ScanTimeouts(int ProcessingMinutes, int UploadMinutes)
{
    public const int DefaultProcessingMinutes = 20;
    public const int DefaultUploadMinutes = 60;
}

/// <summary>
/// Fails scans that will never finish and gives their slot in the monthly allowance back. The worker runs in the background,
/// so a crash or timeout there sends no callback; without this sweep the scan would stay processing and keep its slot.
/// A callback that arrives after the sweep gets 409, like any replay.
/// </summary>
public sealed class StaleScanSweep(
    IScanRepository scans,
    IScanQuotaRepository quota,
    INotificationPublisher notifications,
    ScanTimeouts timeouts,
    ILogger<StaleScanSweep>? logger = null,
    TailorFitMetrics? metrics = null)
{
    public const int BatchSize = 100;
    public const int MaxPasses = 20;
    public const string ProcessingTimedOut = "The scan took too long to process.";
    public const string UploadTimedOut = "The photos were not uploaded in time.";
    public const string RetryTitle = "Body Scan Needs Retry";

    /// <summary>Expires stale scans in batches and returns how many it failed.</summary>
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var processingBefore = now.AddMinutes(-timeouts.ProcessingMinutes);
        var uploadBefore = now.AddMinutes(-timeouts.UploadMinutes);
        var expired = 0;

        // Each pass finalizes what it reads, so the next pass sees the rest. A scan whose save lost a race stays stale only
        // in rare cases; the pass cap keeps such a row from looping and the next run retries it.
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var batch = await scans.ListStaleAsync(processingBefore, uploadBefore, BatchSize, ct);
            foreach (var scan in batch)
            {
                using var logScope = logger?.BeginScope(new Dictionary<string, object> { ["scanId"] = scan.Id });
                if (await ExpireAsync(scan.Id, processingBefore, uploadBefore, now, ct))
                {
                    expired++;
                    metrics?.RecordScanFailed();
                }
            }
            if (batch.Count < BatchSize) break;
        }
        return expired;
    }

    private async Task<bool> ExpireAsync(
        string scanId, DateTimeOffset processingBefore, DateTimeOffset uploadBefore, DateTimeOffset now, CancellationToken ct)
    {
        var scan = await scans.FindAsync(scanId, ct);
        if (scan is null) return false;
        var wasProcessing = scan.Status == ScanStatus.Processing;
        var stale = wasProcessing
            ? (scan.ProcessingStartedAtUtc ?? scan.CreatedAtUtc) < processingBefore
            : scan.Status == ScanStatus.AwaitingUpload && scan.CreatedAtUtc < uploadBefore;
        if (!stale || !scan.Expire(wasProcessing ? ProcessingTimedOut : UploadTimedOut, now)) return false;

        (await quota.FindHeldForScanAsync(scan.Id, ct))?.Release(now);
        if (!await scans.TrySaveChangesAsync(ct)) return false; // the worker's callback finalized it first

        // Someone who never uploaded photos walked away; someone whose scan was processing is waiting for a result.
        if (wasProcessing)
        {
            await notifications.NotifyUserAsync(scan.UserId, "Customer", RetryTitle,
                $"Scan {scan.Id} could not be processed in time. It doesn't count towards your scans this month, so please try again.",
                sendEmail: true, ct);
        }
        return true;
    }
}
