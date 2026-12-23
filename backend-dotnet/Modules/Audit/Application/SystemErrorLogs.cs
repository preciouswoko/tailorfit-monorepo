using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Domain;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Audit.Application;

public sealed record ErrorLogFilter(
    string? Source,
    string? Search,
    int? StatusCode,
    bool UnresolvedOnly);

public interface ISystemErrorRepository
{
    Task AddAsync(SystemErrorLog entry, CancellationToken ct = default);
    Task<SystemErrorLog?> FindAsync(string id, CancellationToken ct = default);
    Task<(IReadOnlyList<SystemErrorLog> Items, int Total)> ListAsync(ErrorLogFilter filter, PageRequest page, CancellationToken ct = default);
    Task<ErrorLogSummaryResponse> GetSummaryAsync(DateTimeOffset sinceUtc, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Deletes entries older than <paramref name="cutoffUtc"/> and returns how many.</summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct = default);
}

/// <summary>Masks personal data and credentials in free text before it is stored.</summary>
public interface IErrorTextMask
{
    string Mask(string text);
}

/// <summary>How long error log entries, which can name a user, are kept (ERROR_LOG_RETENTION_DAYS, default 30).</summary>
public sealed record ErrorLogRetention(TimeSpan KeepFor);

/// <summary>Deletes error log entries past <see cref="ErrorLogRetention"/>.</summary>
public sealed class ErrorLogRetentionSweep(ISystemErrorRepository repository, ErrorLogRetention retention)
{
    public Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default) =>
        repository.DeleteOlderThanAsync(now - retention.KeepFor, ct);
}

/// <summary>
/// Writes each entry in its own scope. The request's DbContext may still hold changes that a rejected or crashed request
/// never meant to save, and saving the log entry through it would commit them.
/// </summary>
public sealed class SystemErrorSink(
    IServiceScopeFactory scopes,
    IErrorTextMask mask,
    TimeProvider clock,
    ILogger<SystemErrorSink> logger) : ISystemErrorSink
{
    public async Task RecordAsync(SystemErrorRecord record, CancellationToken ct = default)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISystemErrorRepository>();

            var email = record.UserEmail;
            if (string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(record.UserId))
            {
                var users = scope.ServiceProvider.GetRequiredService<IUserDirectory>();
                email = await users.GetEmailAsync(record.UserId, ct);
            }

            var entity = SystemErrorLog.Create(
                occurredAtUtc: clock.GetUtcNow(),
                source: record.Source,
                severity: record.Severity,
                statusCode: record.StatusCode,
                method: record.Method,
                route: record.Route is null ? null : mask.Mask(record.Route),
                errorType: record.ErrorType is null ? null : mask.Mask(record.ErrorType),
                message: mask.Mask(record.Message),
                traceId: record.TraceId,
                userId: record.UserId,
                userEmail: email,
                userRole: record.UserRole,
                platform: record.Platform,
                appVersion: record.AppVersion);

            await repository.AddAsync(entity, ct);
        }
        catch (Exception ex)
        {
            // Never disrupt the user's request if error persistence fails.
            logger.LogWarning("Could not persist system error log ({ErrorType}).", ex.GetType().Name);
        }
    }
}

public sealed class ListSystemErrorLogs(ISystemErrorRepository repository, IUserDirectory? users = null)
{
    public async Task<Result<PagedResponse<ErrorLogResponse>>> HandleAsync(
        string? source,
        string? search,
        int? statusCode,
        bool unresolvedOnly,
        PageRequest page,
        CancellationToken ct = default)
    {
        var filter = new ErrorLogFilter(
            Source: string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
            Search: string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            StatusCode: statusCode,
            UnresolvedOnly: unresolvedOnly);

        var (items, total) = await repository.ListAsync(filter, page, ct);

        var emailLookup = new Dictionary<string, string>(StringComparer.Ordinal);
        if (users is not null)
        {
            var missingUserIds = items
                .Where(e => string.IsNullOrWhiteSpace(e.UserEmail) && !string.IsNullOrWhiteSpace(e.UserId))
                .Select(e => e.UserId!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (missingUserIds.Count > 0)
            {
                var contacts = await users.GetContactsAsync(missingUserIds, ct);
                foreach (var c in contacts)
                {
                    if (!string.IsNullOrWhiteSpace(c.Email))
                        emailLookup[c.UserId] = c.Email;
                }
            }
        }

        var mapped = items.Select(e => new ErrorLogResponse(
            e.Id,
            e.OccurredAtUtc,
            e.Source,
            e.Severity,
            e.StatusCode,
            e.Method,
            e.Route,
            e.ErrorType,
            e.Message,
            e.TraceId,
            e.UserId,
            !string.IsNullOrWhiteSpace(e.UserEmail)
                ? e.UserEmail
                : (e.UserId is not null && emailLookup.TryGetValue(e.UserId, out var resolved) ? resolved : null),
            e.UserRole,
            e.Platform,
            e.AppVersion,
            e.ResolvedAtUtc,
            e.ResolvedByUserId)).ToList();

        return new PagedResponse<ErrorLogResponse>(mapped, page.Page, page.PageSize, total);
    }
}

public sealed class GetSystemErrorSummary(ISystemErrorRepository repository, TimeProvider clock)
{
    public Task<ErrorLogSummaryResponse> HandleAsync(CancellationToken ct = default) =>
        repository.GetSummaryAsync(clock.GetUtcNow().AddHours(-24), ct);
}

public sealed class ResolveSystemErrorLog(ISystemErrorRepository repository, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string errorLogId, string adminUserId, CancellationToken ct = default)
    {
        var item = await repository.FindAsync(errorLogId, ct);
        if (item is null) return Error.NotFound();
        item.Resolve(adminUserId, clock.GetUtcNow());
        await repository.SaveChangesAsync(ct);
        return true;
    }
}

public sealed class ReportClientError(ISystemErrorSink sink)
{
    public async Task<Result<bool>> HandleAsync(
        ReportClientErrorRequest request,
        string? authenticatedUserId,
        string? authenticatedEmail,
        string? authenticatedRole,
        string? traceId,
        CancellationToken ct = default)
    {
        var message = request.Message?.Trim();
        if (string.IsNullOrWhiteSpace(message))
            return Error.Validation("message is required.");

        var source = string.Equals(request.Source?.Trim(), "Web", StringComparison.OrdinalIgnoreCase)
            ? "Web"
            : "Mobile";
        // Anyone can call this endpoint, so odd status codes are dropped.
        var statusCode = request.StatusCode is >= 100 and <= 599 ? request.StatusCode : null;
        var severity = statusCode is >= 400 and < 500 ? "Warning" : "Error";

        await sink.RecordAsync(new SystemErrorRecord(
            Source: source,
            Severity: severity,
            StatusCode: statusCode,
            Method: "CLIENT",
            Route: request.Route,
            ErrorType: request.ErrorType ?? "ClientError",
            Message: message,
            TraceId: traceId,
            UserId: authenticatedUserId,
            UserEmail: !string.IsNullOrWhiteSpace(authenticatedEmail) ? authenticatedEmail : request.UserEmail,
            UserRole: authenticatedRole,
            Platform: request.Platform,
            AppVersion: request.AppVersion), ct);

        return true;
    }
}
