using System.Text.Json;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>
/// Handles the worker's signed callback: verify, record the result once, save the measurements as an estimate version of
/// the targeted or first measurement set (created if needed), score it against that person's recent scans (T39), and
/// notify the customer and admins. A scan that asks for a retake gives its scan allowance slot back.
/// </summary>
public sealed class CompleteScan(
    IScanRepository scans,
    IScanQuotaRepository quota,
    IMeasurementSetRepository sets,
    IWebhookSignatureVerifier verifier,
    INotificationPublisher notifications,
    TimeProvider clock,
    TailorFitMetrics? metrics = null,
    ISystemErrorSink? errorSink = null)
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
        if (payload.Status is not (ScanStatus.Completed or ScanStatus.Failed))
            return Error.Validation($"status must be {ScanStatus.Completed} or {ScanStatus.Failed}.");

        ScanJob? finalized = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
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
            if (scan.Status == ScanStatus.Completed && payload.Measurements is { } measured)
            {
                var values = ScanResultMapper.ToValues(measured, scan.HeightCm);
                var setId = await RecordAsSetVersionAsync(scan, values, ct);
                if (setId is not null)
                    scan.RecordConsistency(setId, await ScoreAsync(scan, setId, values, ct));
            }
            if (scan.Status == ScanStatus.Failed || scan.RetakeRecommended)
                (await quota.FindHeldForScanAsync(scan.Id, ct))?.Release(clock.GetUtcNow());

            // One unit of work: the scan result and its measurement version are saved together.
            if (await scans.TrySaveChangesAsync(ct))
            {
                finalized = scan;
                break;
            }
        }
        if (finalized is null) return Error.Conflict("Scan changed meanwhile. Try again.");
        if (finalized.Status == ScanStatus.Failed)
        {
            metrics?.RecordScanFailed();
            if (errorSink is not null)
            {
                await errorSink.RecordAsync(new SystemErrorRecord(
                    Source: "Worker",
                    Severity: "Error",
                    StatusCode: 500,
                    Method: "WEBHOOK",
                    Route: $"/api/scans/{scanId}/complete",
                    ErrorType: "BodyScanFailed",
                    Message: payload.ErrorMessage ?? "Body scan processing failed.",
                    TraceId: null,
                    UserId: finalized.UserId,
                    UserEmail: null,
                    UserRole: "Customer",
                    Platform: "Modal",
                    AppVersion: null), ct);
            }
        }

        var (title, message) = DescribeOutcome(scanId, payload, finalized);
        await notifications.NotifyUserAsync(finalized.UserId, "Customer", title, message, sendEmail: true, ct);
        await notifications.NotifyRoleAsync("Admin", $"Scan {scanId} {payload.Status}", $"User {finalized.UserId} scan finished.", ct: ct);

        return new ScanCompletedResponse(scanId, finalized.Status, finalized.IsEstimate);
    }

    private async Task<ConsistencyResult> ScoreAsync(ScanJob scan, string setId, MeasurementValues values, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var earlier = await scans.ListEarlierCompletedForSetAsync(
            scan.UserId, setId, scan.Id, scan.Method, now - ScanConsistency.Lookback, ScanConsistency.MaxCompared, ct);
        var snapshots = earlier
            .Select(e => (Scan: e, Measured: ScanResultMapper.ParseMeasurements(e.MeasurementsJson)))
            .Where(e => e.Measured is not null && e.Scan.CompletedAtUtc is not null)
            .Select(e => new ScanSnapshot(e.Scan.Id, ScanResultMapper.ToValues(e.Measured!, e.Scan.HeightCm), e.Scan.CompletedAtUtc!.Value));
        return ScanConsistency.Evaluate(values, snapshots, now);
    }

    /// <summary>Saves the estimate as a new version and returns the set it went to, or null when the values are unusable.</summary>
    private async Task<string?> RecordAsSetVersionAsync(ScanJob scan, MeasurementValues values, CancellationToken ct)
    {
        if (values.Validate() is not null) return null; // keep the scan result even if the worker sent unusable numbers

        var entry = new MeasurementEntry(MeasurementSource.Scan, values, null, scan.UserId, scan.Id);
        var now = clock.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(scan.TargetSetId))
        {
            var targeted = await sets.FindOwnedAsync(scan.TargetSetId, scan.UserId, ct);
            if (targeted is not null)
            {
                targeted.AddVersion(entry, now);
                return targeted.Id;
            }
        }

        if (!string.IsNullOrWhiteSpace(scan.TargetName) || scan.TargetRelationship is not null)
        {
            var count = await sets.CountOwnedAsync(scan.UserId, ct);
            if (count < MeasurementSet.MaxSetsPerOwner)
            {
                var rel = scan.TargetRelationship ?? MeasurementRelationship.Self;
                var name = string.IsNullOrWhiteSpace(scan.TargetName)
                    ? MeasurementSet.DefaultNameFor(rel)
                    : scan.TargetName.Trim();
                var created = MeasurementSet.Create(scan.UserId, name, entry, now, rel, scan.TargetGender);
                sets.Add(created);
                return created.Id;
            }
        }

        var set = await sets.FindFirstOwnedAsync(scan.UserId, ct);
        if (set is null)
        {
            set = MeasurementSet.Create(scan.UserId, MeasurementSet.DefaultName, entry, now);
            sets.Add(set);
        }
        else
        {
            set.AddVersion(entry, now);
        }
        return set.Id;
    }

    private static (string Title, string Message) DescribeOutcome(string scanId, ScanCompleteWebhook payload, ScanJob scan)
    {
        if (payload.Status != ScanStatus.Completed)
            return ("Body Scan Needs Retry", $"Scan {scanId} could not be processed: {payload.ErrorMessage}");

        // No measurements in the text: notifications are emailed and pushed to the lock screen.
        if (scan.RetakeRecommended)
            return ("Please Retake Your Body Scan",
                $"Scan {scanId} doesn't match your earlier scans closely enough (consistency {scan.ConsistencyScore}/100). " +
                "Open the app to see why, then retake it in good light. This scan doesn't count toward your monthly scans.");

        return payload.IsEstimate
            ? ("Estimated Measurements Ready",
                $"Estimated measurements from your scan {scanId} are ready. Please check or adjust them before ordering.")
            : ("Your TailorFit 3D Body Scan is Ready", $"Scan {scanId} completed with 3D measurements.");
    }
}
