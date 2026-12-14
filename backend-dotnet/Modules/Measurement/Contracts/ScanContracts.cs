namespace TailorFit.Modules.Measurement.Contracts;

public record CreateScanRequest(
    double HeightCm,
    double? WeightKg,
    string? TargetSetId = null,
    string? TargetName = null,
    string? TargetRelationship = null);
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
    DateTimeOffset? CompletedAtUtc);

public record BodyMeasurements(
    double ChestCm,
    double WaistCm,
    double HipsCm,
    double ShoulderCm,
    double SleeveCm,
    double NeckCm,
    double InseamCm);

/// <summary>Outcome of erasing the caller's body-scan data: rows deleted and photo keys sent to R2.</summary>
public record ScanDataDeletedResponse(int DeletedScans, int DeletedPhotos);

/// <summary>Body of the HMAC-signed callback the scan worker posts to /api/scans/{scanId}/complete.</summary>
public record ScanCompleteWebhook(
    string ScanId,
    string UserId,
    string Status,
    bool IsEstimate,
    string? Method,
    string? AvatarGlbUrl,
    BodyMeasurements? Measurements,
    string? ErrorMessage);
