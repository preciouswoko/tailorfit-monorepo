using Microsoft.EntityFrameworkCore;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Infrastructure.Persistence;

internal sealed class TailorProfileRepository(TailorFitDbContext db) : ITailorProfileRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<TailorProfile> Profiles => db.Set<TailorProfile>();

    private IQueryable<TailorProfile> WithChildren => Profiles.Include(p => p.Photos).Include(p => p.KycDocuments);

    public Task<TailorProfile?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(p => p.UserId == userId, ct);

    public Task<TailorProfile?> FindAsync(string tailorId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(p => p.Id == tailorId, ct);

    public async Task<(IReadOnlyList<TailorProfile> Items, int Total)> SearchAsync(TailorSearch search, CancellationToken ct = default)
    {
        var query = Profiles.AsNoTracking().Where(p => p.Status == search.Status);
        if (search.CountryCode is not null) query = query.Where(p => p.CountryCode == search.CountryCode);
        if (search.City is not null) query = query.Where(p => p.City.ToLower() == search.City.ToLower());
        if (search.PriceBand is { } band) query = query.Where(p => p.PriceBand == band);

        var total = await query.CountAsync(ct);
        var ordered = search.OldestSubmissionFirst
            ? query.OrderBy(p => p.SubmittedAtUtc).ThenBy(p => p.Id)
            : query.OrderBy(p => p.BusinessName).ThenBy(p => p.Id);

        var items = await ordered
            .Skip(search.Page.Skip)
            .Take(search.Page.PageSize)
            .Include(p => p.Photos)
            .Include(p => p.KycDocuments)
            .AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }

    public void Add(TailorProfile profile) => Profiles.Add(profile);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

/// <summary>Read-only answers for other modules; never exposes the entity.</summary>
internal sealed class TailorDirectory(TailorFitDbContext db, TailorBlacklistScreen screen, TailorMapper mapper) : ITailorDirectory
{
    public async Task<bool> IsBlacklistedAsync(string userId, CancellationToken ct = default)
    {
        var businessPhone = await db.Set<TailorProfile>().AsNoTracking()
            .Where(p => p.UserId == userId).Select(p => p.BusinessPhone).FirstOrDefaultAsync(ct);
        return (await screen.BlockedAsync([new TailorToScreen(userId, businessPhone)], ct)).Count > 0;
    }

    public Task<TailorReference?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        db.Set<TailorProfile>().AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new TailorReference(p.Id, p.UserId, p.Status == VerificationStatus.Verified))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<string, TailorReference>> FindByIdsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default)
    {
        if (tailorIds.Count == 0) return new Dictionary<string, TailorReference>();
        var list = await db.Set<TailorProfile>().AsNoTracking()
            .Where(p => tailorIds.Contains(p.Id))
            .Select(p => new TailorReference(p.Id, p.UserId, p.Status == VerificationStatus.Verified))
            .ToListAsync(ct);
        return list.ToDictionary(r => r.TailorId, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetCoverPhotoUrlsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default)
    {
        if (tailorIds.Count == 0) return new Dictionary<string, string>();
        var covers = await db.Set<TailorProfile>().AsNoTracking()
            .Where(p => tailorIds.Contains(p.Id))
            .Select(p => new { p.Id, ObjectKey = p.Photos.OrderBy(x => x.CreatedAtUtc).Select(x => x.ObjectKey).FirstOrDefault() })
            .ToListAsync(ct);

        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var cover in covers)
        {
            if (mapper.PhotoLink(cover.ObjectKey) is { } link) links[cover.Id] = link;
        }
        return links;
    }

    public Task<TailorLocation?> FindLocationAsync(string userId, CancellationToken ct = default) =>
        db.Set<TailorProfile>().AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new TailorLocation(p.BusinessName, p.AddressLine, p.City, p.Region, p.CountryCode, p.PostalCode, p.Latitude, p.Longitude, p.BusinessPhone))
            .FirstOrDefaultAsync(ct);

    public Task<int> CountPendingVerificationAsync(CancellationToken ct = default) =>
        db.Set<TailorProfile>().CountAsync(p => p.Status == VerificationStatus.Pending, ct);
}
