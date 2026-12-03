namespace TailorFit.Modules.Measurement.Contracts;

public record CreateScanRequest(double HeightCm, double? WeightKg);
public record CreateScanResponse(string ScanId, string FrontUploadUrl, string SideUploadUrl, string Status);
public record ScanDispatchedResponse(string ScanId, string Status);
public record ScanCompletedResponse(string ScanId, string Status, bool IsEstimate);

public record BodyMeasurements(
    double ChestCm,
    double WaistCm,
    double HipsCm,
    double ShoulderCm,
    double SleeveCm,
    double NeckCm,
    double InseamCm);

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
