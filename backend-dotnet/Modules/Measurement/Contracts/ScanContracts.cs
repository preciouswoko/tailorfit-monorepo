namespace TailorFit.Modules.Measurement.Contracts;

public record CreateScanRequest(
    double HeightCm,
    double? WeightKg,
    string? TargetSetId = null,
    string? TargetName = null,
    string? TargetRelationship = null,
    string? TargetGender = null);
public record CreateScanResponse(string ScanId, string FrontUploadUrl, string SideUploadUrl, string Status);
public record ScanDispatchedResponse(string ScanId, string Status);
public record ScanCompletedResponse(string ScanId, string Status, bool IsEstimate);

/// <summary>A stored scan as read back by the owner. <see cref="Measurements"/> is null until processing completes.</summary>
public record ScanResultResponse(
    string ScanId,
    string Status,
    bool IsEstimate,
    string? Method,
    string? AvatarGlbUrl,
    BodyMeasurements? Measurements,
    string? ErrorMessage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    int? ConsistencyScore = null,
    bool RetakeRecommended = false,
    IReadOnlyList<string>? RetakeReasons = null);

/// <summary>
/// Scan estimates in centimetres. The first seven come from every scan; the rest are null on scans processed before
/// they were added.
/// </summary>
public record BodyMeasurements(
    double ChestCm,
    double WaistCm,
    double HipsCm,
    double ShoulderCm,
    double SleeveCm,
    double NeckCm,
    double InseamCm,
    double? BicepCm = null,
    double? WristCm = null,
    double? BackLengthCm = null,
    double? TopLengthCm = null,
    double? OutseamCm = null,
    double? ThighCm = null,
    double? KneeCm = null,
    double? AnkleCm = null)
{
    /// <summary>Around the fullest part of the stomach (body or belly).</summary>
    public double? StomachCm { get; init; }

    /// <summary>Around where trousers or a skirt sit, below the natural waist.</summary>
    public double? LowerWaistCm { get; init; }

    /// <summary>Around the hip bones, between waist and hips (upper hip).</summary>
    public double? HighHipCm { get; init; }

    /// <summary>Around the ribs just under the bust (round underbust).</summary>
    public double? UnderbustCm { get; init; }

    /// <summary>From the shoulder beside the neck, over the chest, to the waist.</summary>
    public double? HalfLengthCm { get; init; }

    /// <summary>From the shoulder beside the neck to the bust point.</summary>
    public double? ShoulderToBustCm { get; init; }

    /// <summary>From the shoulder beside the neck to just under the bust.</summary>
    public double? ShoulderToUnderbustCm { get; init; }

    /// <summary>Between the two bust points.</summary>
    public double? BustSpanCm { get; init; }

    /// <summary>Across the front from armhole to armhole.</summary>
    public double? AcrossChestCm { get; init; }

    /// <summary>Across the shoulder blades from armhole to armhole.</summary>
    public double? AcrossBackCm { get; init; }

    /// <summary>Around the shoulder joint and under the arm.</summary>
    public double? ArmholeCm { get; init; }

    /// <summary>Around the head where a cap sits.</summary>
    public double? HeadCm { get; init; }

    /// <summary>Around the elbow.</summary>
    public double? ElbowCm { get; init; }

    /// <summary>Around the fullest part of the forearm.</summary>
    public double? ForearmCm { get; init; }

    /// <summary>From the shoulder bone to the elbow.</summary>
    public double? ElbowLengthCm { get; init; }

    /// <summary>Around the finished sleeve opening.</summary>
    public double? SleeveHemCm { get; init; }

    /// <summary>From the waist straight down to the crotch (rise).</summary>
    public double? CrotchDepthCm { get; init; }

    /// <summary>From the front waist, between the legs, to the back waist.</summary>
    public double? CrotchLengthCm { get; init; }

    /// <summary>From the waist to the knee.</summary>
    public double? KneeLengthCm { get; init; }

    /// <summary>Around the fullest part of the calf.</summary>
    public double? CalfCm { get; init; }

    /// <summary>Around the finished trouser opening.</summary>
    public double? TrouserBottomCm { get; init; }

    /// <summary>From the nape to the hem of a suit jacket.</summary>
    public double? JacketLengthCm { get; init; }

    /// <summary>From the waist to the hem of a skirt or wrapper.</summary>
    public double? SkirtLengthCm { get; init; }

    /// <summary>From the shoulder to the hem of a gown or full-length dress.</summary>
    public double? GownLengthCm { get; init; }

    /// <summary>From the shoulder to the hem of an agbada.</summary>
    public double? AgbadaLengthCm { get; init; }

    /// <summary>From wrist to wrist across the shoulders with the arms out.</summary>
    public double? AgbadaWidthCm { get; init; }
}

/// <summary>Outcome of erasing the caller's body-scan data: rows deleted and photo keys sent to R2.</summary>
public record ScanDataDeletedResponse(int DeletedScans, int DeletedPhotos);

/// <summary>Body of the HMAC-signed callback the scan worker posts to /api/scans/{scanId}/complete.</summary>
public record ScanCompleteWebhook(
    string ScanId,
    string Status,
    bool IsEstimate,
    string? Method,
    string? AvatarGlbUrl,
    BodyMeasurements? Measurements,
    string? ErrorMessage);
