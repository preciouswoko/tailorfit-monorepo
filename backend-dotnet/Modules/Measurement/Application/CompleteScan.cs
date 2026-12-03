using System.Text.Json;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>Handles the worker's signed callback: verify, record the result once, notify the customer and admins.</summary>
public sealed class CompleteScan(IScanRepository scans, IWebhookSignatureVerifier verifier, INotificationPublisher notifications)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<ScanCompletedResponse>> HandleAsync(
        string scanId, string rawBody, string? timestamp, string? signature, CancellationToken ct = default)
    {
        if (!verifier.IsConfigured)
            return Error.Unavailable("Webhook verification secret is not configured (fail-closed).");

        if (!verifier.Verify(timestamp, signature, rawBody))
            return Error.Unauthorized("Invalid or expired HMAC signature.");

        var payload = JsonSerializer.Deserialize<ScanCompleteWebhook>(rawBody, JsonOptions);
        if (payload is null) return Error.Validation("Invalid JSON payload.");
        if (!string.Equals(payload.ScanId, scanId, StringComparison.Ordinal))
            return Error.Validation("URL scanId does not match body scanId.");

        var scan = await scans.FindAsync(scanId, ct);
        if (scan is null) return Error.NotFound();
        if (scan.IsFinalized) return Error.Conflict("Scan already finalized (replay rejected).");

        scan.Complete(
            payload.Status,
            payload.IsEstimate,
            payload.Method,
            payload.AvatarGlbUrl,
            payload.Measurements is null ? null : JsonSerializer.Serialize(payload.Measurements),
            payload.ErrorMessage);
        await scans.SaveChangesAsync(ct);

        var (title, message) = DescribeOutcome(scanId, payload);
        await notifications.NotifyUserAsync(scan.UserId, "Customer", title, message, sendEmail: true, ct);
        await notifications.NotifyRoleAsync("Admin", $"Scan {scanId} {payload.Status}", $"User {scan.UserId} scan finished.", ct: ct);

        return new ScanCompletedResponse(scanId, scan.Status, scan.IsEstimate);
    }

    private static (string Title, string Message) DescribeOutcome(string scanId, ScanCompleteWebhook payload)
    {
        if (payload.Status != ScanStatus.Completed)
            return ("Body Scan Needs Retry", $"Scan {scanId} could not be processed: {payload.ErrorMessage}");

        return payload.IsEstimate
            ? ("Estimated Measurements Ready",
                $"Height-based measurement estimates for scan {scanId} are ready. Please verify or adjust before ordering.")
            : ("Your TailorFit 3D Body Scan is Ready", $"Scan {scanId} completed with 3D measurements.");
    }
}
