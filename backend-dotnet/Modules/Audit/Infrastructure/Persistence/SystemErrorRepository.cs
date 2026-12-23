using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Domain;

namespace TailorFit.Modules.Audit.Infrastructure.Persistence;

internal sealed class SystemErrorRepository(TailorFitDbContext db) : ISystemErrorRepository
{
    private DbSet<SystemErrorLog> Logs => db.Set<SystemErrorLog>();

    public async Task AddAsync(SystemErrorLog entry, CancellationToken ct = default)
    {
        Logs.Add(entry);
        await db.SaveChangesAsync(ct);
    }

    public Task<SystemErrorLog?> FindAsync(string id, CancellationToken ct = default) =>
        Logs.FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<(IReadOnlyList<SystemErrorLog> Items, int Total)> ListAsync(
        ErrorLogFilter filter, PageRequest page, CancellationToken ct = default)
    {
        var query = Logs.AsNoTracking();
        if (filter.Source is not null)
            query = query.Where(e => e.Source == filter.Source);
        if (filter.StatusCode is not null)
            query = query.Where(e => e.StatusCode == filter.StatusCode);
        if (filter.UnresolvedOnly)
            query = query.Where(e => e.ResolvedAtUtc == null);
        if (filter.Search is not null)
        {
            var term = $"%{filter.Search}%";
            query = query.Where(e =>
                (e.UserEmail != null && EF.Functions.ILike(e.UserEmail, term)) ||
                (e.UserId != null && EF.Functions.ILike(e.UserId, term)) ||
                (e.Route != null && EF.Functions.ILike(e.Route, term)) ||
                (e.ErrorType != null && EF.Functions.ILike(e.ErrorType, term)) ||
                EF.Functions.ILike(e.Message, term) ||
                (e.TraceId != null && EF.Functions.ILike(e.TraceId, term)));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(e => e.OccurredAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return (items, total);
    }

    public async Task<ErrorLogSummaryResponse> GetSummaryAsync(DateTimeOffset sinceUtc, CancellationToken ct = default)
    {
        var recent = Logs.AsNoTracking().Where(e => e.OccurredAtUtc >= sinceUtc);
        var last24h = await recent.CountAsync(ct);
        var unresolved = await Logs.AsNoTracking().CountAsync(e => e.ResolvedAtUtc == null, ct);
        var serverErrors = await recent.CountAsync(e => e.StatusCode != null && e.StatusCode >= 500, ct);
        var authErrors = await recent.CountAsync(e =>
            e.StatusCode == 401 || e.StatusCode == 403 ||
            (e.Route != null && EF.Functions.ILike(e.Route, "%/auth/%")), ct);
        var affectedEmails = await recent
            .Where(e => e.UserEmail != null && e.UserEmail != "")
            .Select(e => e.UserEmail!)
            .Distinct()
            .CountAsync(ct);

        return new ErrorLogSummaryResponse(last24h, unresolved, serverErrors, authErrors, affectedEmails);
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken ct = default) =>
        Logs.Where(e => e.OccurredAtUtc < cutoffUtc).ExecuteDeleteAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
