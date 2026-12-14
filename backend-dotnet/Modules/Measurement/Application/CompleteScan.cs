using System.Text.Json;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>
/// Handles the worker's signed callback: verify, record the result once, save the measurements as an estimate version of
/// the user's first measurement set (created if they have none), and notify the customer and admins.
/// </summary>
public sealed class CompleteScan(
    IScanRepository scans,
    IScanQuotaRepository quota,
    IMeasurementSetRepository sets,
    IWebhookSignatureVerifier verifier,
    INotificationPublisher notifications,
    TimeProvider clock)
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
                await RecordAsSetVersionAsync(scan, measured, ct);
            if (scan.Status == ScanStatus.Failed)
                (await quota.FindHeldForScanAsync(scan.Id, ct))?.Release(clock.GetUtcNow());

            // One unit of work: the scan result and its measurement version are saved together.
            if (await scans.TrySaveChangesAsync(ct))
            {
                finalized = scan;
                break;
            }
        }
        if (finalized is null) return Error.Conflict("Scan changed meanwhile. Try again.");

        var (title, message) = DescribeOutcome(scanId, payload);
        await notifications.NotifyUserAsync(finalized.UserId, "Customer", title, message, sendEmail: true, ct);
        await notifications.NotifyRoleAsync("Admin", $"Scan {scanId} {payload.Status}", $"User {finalized.UserId} scan finished.", ct: ct);

        return new ScanCompletedResponse(scanId, finalized.Status, finalized.IsEstimate);
    }

    private async Task RecordAsSetVersionAsync(ScanJob scan, BodyMeasurements measured, CancellationToken ct)
    {
        var values = new MeasurementValues(
            NeckCm: measured.NeckCm, ShoulderCm: measured.ShoulderCm, ChestCm: measured.ChestCm, WaistCm: measured.WaistCm,
            HipsCm: measured.HipsCm, SleeveCm: measured.SleeveCm, BicepCm: null, WristCm: null, BackLengthCm: null,
            TopLengthCm: null, InseamCm: measured.InseamCm, OutseamCm: null, ThighCm: null, KneeCm: null, AnkleCm: null,
            HeightCm: scan.HeightCm);
        if (values.Validate() is not null) return; // keep the scan result even if the worker sent unusable numbers

        var entry = new MeasurementEntry(MeasurementSource.Scan, values, null, scan.UserId, scan.Id);
        var now = clock.GetUtcNow();

        if (!string.IsNullOrWhiteSpace(scan.TargetSetId))
        {
            var targeted = await sets.FindOwnedAsync(scan.TargetSetId, scan.UserId, ct);
            if (targeted is not null)
            {
                targeted.AddVersion(entry, now);
                return;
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
                sets.Add(MeasurementSet.Create(scan.UserId, name, entry, now, rel));
                return;
            }
        }

        var set = await sets.FindFirstOwnedAsync(scan.UserId, ct);
        if (set is null)
            sets.Add(MeasurementSet.Create(scan.UserId, MeasurementSet.DefaultName, entry, now));
        else
            set.AddVersion(entry, now);
    }

    private static (string Title, string Message) DescribeOutcome(string scanId, ScanCompleteWebhook payload)
    {
        if (payload.Status != ScanStatus.Completed)
            return ("Body Scan Needs Retry", $"Scan {scanId} could not be processed: {payload.ErrorMessage}");

        return payload.IsEstimate
            ? ("Estimated Measurements Ready",
                $"Estimated measurements from your scan {scanId} are ready. Please check or adjust them before ordering.")
            : ("Your TailorFit 3D Body Scan is Ready", $"Scan {scanId} completed with 3D measurements.");
    }
}
