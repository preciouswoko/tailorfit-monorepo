using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>
/// Starts a body scan. Requires the user's current consent to body-scan processing (NDPA), and (T25) a scan left this
/// month: free users have a monthly allowance plus any extra scans support granted; Premium is unlimited.
/// </summary>
public sealed class CreateScan(
    IScanRepository scans,
    IScanQuotaRepository quota,
    ScanQuotaCalculator allowances,
    IMeasurementSetRepository sets,
    IObjectStorage storage,
    IConsentRegistry consents,
    TimeProvider clock)
{
    public const string QuotaUsedMessage = "You've used this month's free scans. Upgrade to Premium for unlimited scans, or scan again next month.";

    private const string PhotoContentType = "image/jpeg";

    public async Task<Result<CreateScanResponse>> HandleAsync(string userId, CreateScanRequest request, CancellationToken ct = default)
    {
        if (!ScanJob.IsValidHeight(request.HeightCm))
            return Error.Validation($"HeightCm must be between {ScanJob.MinHeightCm} and {ScanJob.MaxHeightCm}.");

        var targetSetId = string.IsNullOrWhiteSpace(request.TargetSetId) ? null : request.TargetSetId.Trim();
        var targetName = string.IsNullOrWhiteSpace(request.TargetName) ? null : request.TargetName.Trim();
        if (targetName is not null && !MeasurementSet.IsValidName(targetName))
            return Error.Validation($"targetName is at most {MeasurementSet.MaxNameLength} characters.");
        if (!MeasurementMapper.TryParseRelationship(request.TargetRelationship, out var targetRelationship))
            return Error.Validation($"targetRelationship must be one of {string.Join(", ", Enum.GetNames<MeasurementRelationship>())}.");
        if (!Genders.TryParse(request.TargetGender, out var targetGender)) return Error.Validation($"targetG{Genders.InvalidMessage[1..]}");
        var isChild = targetRelationship == MeasurementRelationship.Child;
        if (targetSetId is not null)
        {
            var owned = await sets.FindOwnedAsync(targetSetId, userId, ct);
            if (owned is null)
                return Error.Validation("targetSetId must be one of your own measurement profiles.");
            isChild = owned.Relationship == MeasurementRelationship.Child;
        }

        if (!await consents.HasCurrentConsentAsync(userId, ConsentPurposes.BodyScanProcessing, ct))
            return Error.PreconditionRequired("Consent to body-scan processing is required before scanning.");

        if (!storage.IsConfigured)
            return Error.Unavailable("Cloudflare R2 storage is not configured.");

        // The worker's weight formula was fitted to adults and gives a child the wrong shape, so a child's scan uses photos only.
        var weightKg = isChild ? null : request.WeightKg;

        // Two scans started at once can't both take the last free slot: the second save fails and is re-checked.
        ScanJob? scan = null;
        for (var attempt = 0; attempt < 3 && scan is null; attempt++)
        {
            var now = clock.GetUtcNow();
            var allowance = await allowances.GetAsync(userId, now, ct);
            int? slot = null;
            if (!allowance.IsPremium)
            {
                slot = allowance.NextSlot();
                if (slot is null) return Error.PaymentRequired(QuotaUsedMessage);
            }

            var started = ScanJob.Start(userId, request.HeightCm, weightKg, targetSetId, targetName, targetRelationship, targetGender);
            scans.Add(started);
            quota.Add(ScanQuotaUse.Take(userId, started.Id, slot, now));
            if (await quota.TrySaveChangesAsync(ct)) scan = started;
        }
        if (scan is null) return Error.Conflict("Your scans changed meanwhile. Try again.");

        return new CreateScanResponse(
            scan.Id,
            storage.CreatePresignedPutUrl(scan.FrontObjectKey, PhotoContentType),
            storage.CreatePresignedPutUrl(scan.SideObjectKey, PhotoContentType),
            scan.Status);
    }
}
