using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Measurement.Domain;

/// <summary>
/// One body-scan request: photos uploaded to object storage, processed by the scan worker, then completed or failed.
/// Results stay flagged as estimates until real 3D inference is active.
/// </summary>
public sealed class ScanJob
{
    public const double MinHeightCm = 60;
    public const double MaxHeightCm = 250;

    private ScanJob() { }

    public string Id { get; private set; } = $"SCN-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public double HeightCm { get; private set; }
    public double? WeightKg { get; private set; }
    /// <summary>Optional existing measurement set to append this scan estimate to instead of the user's first set.</summary>
    public string? TargetSetId { get; private set; }
    /// <summary>Optional name for a new family measurement profile when <see cref="TargetSetId"/> is null.</summary>
    public string? TargetName { get; private set; }
    /// <summary>Optional relationship for a new family measurement profile when <see cref="TargetSetId"/> is null.</summary>
    public MeasurementRelationship? TargetRelationship { get; private set; }
    /// <summary>Optional gender for a new family measurement profile when <see cref="TargetSetId"/> is null.</summary>
    public Gender? TargetGender { get; private set; }
    public string FrontObjectKey { get; private set; } = string.Empty;
    public string SideObjectKey { get; private set; } = string.Empty;
    public string Status { get; private set; } = ScanStatus.AwaitingUpload;

    /// <summary>When the front and side photos were deleted from storage after the scan finished (NDPA, T41).</summary>
    public DateTimeOffset? PhotosDeletedAtUtc { get; private set; }
    public bool IsEstimate { get; private set; } = true;
    public string? Method { get; private set; }
    public string? AvatarGlbUrl { get; private set; }
    public string? MeasurementsJson { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    /// <summary>When the scan was handed to the worker. The stale-scan sweep times out scans that stay processing too long.</summary>
    public DateTimeOffset? ProcessingStartedAtUtc { get; private set; }

    /// <summary>The measurement set this scan's estimate was saved to; later scans of the same set are compared with it.</summary>
    public string? RecordedSetId { get; private set; }

    /// <summary>0 to 100: how well this scan agrees with the person's recent scans (T39). Null for a first scan.</summary>
    public int? ConsistencyScore { get; private set; }
    public bool RetakeRecommended { get; private set; }

    /// <summary>Why a retake is recommended: one plain sentence per measurement that disagrees, one per line.</summary>
    public string? RetakeReasons { get; private set; }

    public IReadOnlyList<string> RetakeReasonList =>
        string.IsNullOrEmpty(RetakeReasons) ? [] : RetakeReasons.Split('\n');

    /// <summary>The earlier scan this one agreed with best.</summary>
    public string? ComparedScanId { get; private set; }

    public bool IsFinalized => Status is ScanStatus.Completed or ScanStatus.Failed;

    public static bool IsValidHeight(double heightCm) => heightCm is >= MinHeightCm and <= MaxHeightCm;

    public static ScanJob Start(
        string userId,
        double heightCm,
        double? weightKg,
        string? targetSetId = null,
        string? targetName = null,
        MeasurementRelationship? targetRelationship = null,
        Gender? targetGender = null)
    {
        var scan = new ScanJob
        {
            UserId = userId,
            HeightCm = heightCm,
            WeightKg = weightKg,
            TargetSetId = string.IsNullOrWhiteSpace(targetSetId) ? null : targetSetId.Trim(),
            TargetName = string.IsNullOrWhiteSpace(targetName) ? null : targetName.Trim(),
            TargetRelationship = targetRelationship,
            TargetGender = targetGender
        };
        scan.FrontObjectKey = $"uploads/{scan.Id}/front.jpg";
        scan.SideObjectKey = $"uploads/{scan.Id}/side.jpg";
        return scan;
    }

    public void MarkProcessing(DateTimeOffset now)
    {
        if (Status != ScanStatus.AwaitingUpload)
            throw new InvalidOperationException($"Scan is already {Status}.");
        Status = ScanStatus.Processing;
        ProcessingStartedAtUtc = now;
    }

    /// <summary>
    /// Fails a scan the worker never answered for, or whose photos were never uploaded. Returns false when the scan was
    /// already finalized, for example by a callback that arrived first.
    /// </summary>
    public bool Expire(string reason, DateTimeOffset now)
    {
        if (IsFinalized) return false;
        Status = ScanStatus.Failed;
        ErrorMessage = reason;
        CompletedAtUtc = now;
        return true;
    }

    public bool FailDispatch(string reason)
    {
        if (IsFinalized) return false;
        Status = ScanStatus.Failed;
        ErrorMessage = reason;
        return true;
    }

    /// <summary>Records the worker's result. Replays of a finalized scan are rejected.</summary>
    public void Complete(string status, bool isEstimate, string? method, string? avatarGlbUrl, string? measurementsJson, string? errorMessage)
    {
        if (IsFinalized)
            throw new InvalidOperationException("Scan already finalized.");

        Status = status;
        IsEstimate = isEstimate;
        Method = method;
        AvatarGlbUrl = avatarGlbUrl;
        MeasurementsJson = measurementsJson;
        ErrorMessage = errorMessage;
        CompletedAtUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>Records where the completed scan's estimate was saved and how consistent it was with earlier scans.</summary>
    public void RecordConsistency(string recordedSetId, ConsistencyResult result)
    {
        if (Status != ScanStatus.Completed)
            throw new InvalidOperationException("Only a completed scan has a consistency score.");
        RecordedSetId = recordedSetId;
        ConsistencyScore = result.Score;
        RetakeRecommended = result.RetakeRecommended;
        RetakeReasons = result.RetakeRecommended && result.RetakeReasons.Count > 0
            ? string.Join('\n', result.RetakeReasons)
            : null;
        ComparedScanId = result.ComparedScanId;
    }
}

public static class ScanStatus
{
    public const string AwaitingUpload = "AwaitingUpload";
    public const string Processing = "Processing";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
}
