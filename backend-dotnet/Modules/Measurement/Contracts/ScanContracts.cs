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
/// Scan estimates in centimetres. The first seven come from every scan; the other eight were added in T39 and are null on
/// scans processed before it.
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
    double? AnkleCm = null);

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
