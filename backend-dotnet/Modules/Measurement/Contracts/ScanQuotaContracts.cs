namespace TailorFit.Modules.Measurement.Contracts;

public sealed record ScanQuotaResponse(
    bool IsPremium, int FreeScansPerMonth, int ExtraScansThisMonth, int UsedThisMonth, int? Remaining, DateTimeOffset ResetsAtUtc);

public sealed record GrantScanQuotaRequest(int? ExtraScans, string? Reason);

public sealed record SetMonthlyScanLimitRequest(int? MonthlyScans, string? Reason);

public sealed record ScanQuotaGrantResponse(
    string Id, string UserId, string Month, int ExtraScans, string Reason, string GrantedByUserId, DateTimeOffset CreatedAtUtc);

public sealed record AdminScanQuotaResponse(
    string UserId,
    ScanQuotaResponse Quota,
    IReadOnlyList<ScanQuotaGrantResponse> Grants,
    int? MonthlyLimitOverride = null);
