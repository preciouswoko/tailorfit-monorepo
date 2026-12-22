namespace TailorFit.BuildingBlocks.Application;

/// <summary>Structured error event persisted for the Admin Error Logs dashboard.</summary>
public sealed record SystemErrorRecord(
    string Source,
    string Severity,
    int? StatusCode,
    string? Method,
    string? Route,
    string? ErrorType,
    string Message,
    string? TraceId,
    string? UserId,
    string? UserEmail,
    string? UserRole,
    string? Platform,
    string? AppVersion);

/// <summary>
/// Persists API, worker, and client-reported errors so admins can see what failed and who was affected.
/// Implementations must never throw back into the request pipeline.
/// </summary>
public interface ISystemErrorSink
{
    Task RecordAsync(SystemErrorRecord record, CancellationToken ct = default);
}
