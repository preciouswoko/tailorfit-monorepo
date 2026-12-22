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
}

public sealed class SystemErrorSink(
    ISystemErrorRepository repository,
    TimeProvider clock,
    ILogger<SystemErrorSink> logger,
    IUserDirectory? users = null) : ISystemErrorSink
{
    public async Task RecordAsync(SystemErrorRecord record, CancellationToken ct = default)
    {
        try
        {
            var email = record.UserEmail;
            if (string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(record.UserId) && users is not null)
            {
                email = await users.GetEmailAsync(record.UserId, ct);
            }

            var entity = SystemErrorLog.Create(
                occurredAtUtc: clock.GetUtcNow(),
                source: record.Source,
                severity: record.Severity,
                statusCode: record.StatusCode,
                method: record.Method,
                route: record.Route,
                errorType: record.ErrorType,
                message: record.Message,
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
        var severity = request.StatusCode is >= 400 and < 500 ? "Warning" : "Error";

        await sink.RecordAsync(new SystemErrorRecord(
            Source: source,
            Severity: severity,
            StatusCode: request.StatusCode,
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
