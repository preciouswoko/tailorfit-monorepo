using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Domain;

namespace TailorFit.Modules.Audit.Infrastructure.Persistence;

/// <summary>Append-only storage: this repository can add and read, nothing else.</summary>
internal sealed class AuditRepository(TailorFitDbContext db) : IAuditRepository
{
    private DbSet<AuditEntry> Entries => db.Set<AuditEntry>();

    public async Task AddAsync(AuditEntry entry, CancellationToken ct = default)
    {
        Entries.Add(entry);
        await db.SaveChangesAsync(ct);
    }

    public async Task<(IReadOnlyList<AuditEntry> Items, int Total)> ListAsync(
        AuditFilter filter, PageRequest page, CancellationToken ct = default)
    {
        var query = Entries.AsNoTracking();
        if (filter.Action is not null) query = query.Where(e => e.Action == filter.Action);
        if (filter.SubjectType is not null) query = query.Where(e => e.SubjectType == filter.SubjectType);
        if (filter.SubjectId is not null) query = query.Where(e => e.SubjectId == filter.SubjectId);
        if (filter.ActorUserId is not null) query = query.Where(e => e.ActorUserId == filter.ActorUserId);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenByDescending(e => e.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return (items, total);
    }
}
