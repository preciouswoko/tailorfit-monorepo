using Microsoft.EntityFrameworkCore;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Infrastructure.Persistence;

internal sealed class RiderProfileRepository(TailorFitDbContext db) : IRiderProfileRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<RiderProfile> Profiles => db.Set<RiderProfile>();

    private IQueryable<RiderProfile> WithChildren => Profiles.Include(p => p.Documents);

    public Task<RiderProfile?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(p => p.UserId == userId, ct);

    public Task<RiderProfile?> FindAsync(string riderId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(p => p.Id == riderId, ct);

    public async Task<(IReadOnlyList<RiderProfile> Items, int Total)> SearchAsync(
        RiderSearch search, CancellationToken ct = default)
    {
        var query = Profiles.AsNoTracking().Where(p => p.Status == search.Status);
        var total = await query.CountAsync(ct);

        var ordered = search.OldestSubmissionFirst
            ? query.OrderBy(p => p.SubmittedAtUtc).ThenBy(p => p.Id)
            : query.OrderBy(p => p.PlateNumber).ThenBy(p => p.Id);

        var items = await ordered
            .Skip(search.Page.Skip)
            .Take(search.Page.PageSize)
            .Include(p => p.Documents)
            .AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<RiderProfile>> FindQuietOnlineAsync(
        DateTimeOffset seenBefore, int limit, CancellationToken ct = default) =>
        await Profiles
            .Where(p => p.IsOnline && (p.LastLocationPingAtUtc ?? p.OnlineSinceUtc) < seenBefore)
            .OrderBy(p => p.LastLocationPingAtUtc ?? p.OnlineSinceUtc)
            .ThenBy(p => p.Id)
            .Take(limit)
            .ToListAsync(ct);

    public void Add(RiderProfile profile) => Profiles.Add(profile);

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
internal sealed class RiderDirectory(TailorFitDbContext db, IRiderLocations locations) : IRiderDirectory
{
    public Task<RiderReference?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        db.Set<RiderProfile>().AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new RiderReference(
                p.Id, p.UserId, p.Status == RiderVerificationStatus.Verified, p.IsOnline, p.VehicleType.ToString(), p.LicenceExpiry, p.City))
            .FirstOrDefaultAsync(ct);

    public Task<RiderReference?> FindAsync(string riderId, CancellationToken ct = default) =>
        db.Set<RiderProfile>().AsNoTracking()
            .Where(p => p.Id == riderId)
            .Select(p => new RiderReference(
                p.Id, p.UserId, p.Status == RiderVerificationStatus.Verified, p.IsOnline, p.VehicleType.ToString(), p.LicenceExpiry, p.City))
            .FirstOrDefaultAsync(ct);

    public async Task<RiderPosition?> FindPositionAsync(string riderId, CancellationToken ct = default)
    {
        var lastPing = await db.Set<RiderProfile>().AsNoTracking()
            .Where(p => p.Id == riderId && p.IsOnline)
            .Select(p => p.LastLocationPingAtUtc)
            .FirstOrDefaultAsync(ct);
        if (lastPing is not { } at || !locations.IsAvailable) return null;

        try
        {
            return await locations.FindAsync(riderId, ct) is { } point
                ? new RiderPosition(riderId, point.Latitude, point.Longitude, at)
                : null;
        }
        catch (RiderLocationUnavailableException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<VerifiedRiderEntry>> ListVerifiedAsync(string? city = null, CancellationToken ct = default)
    {
        var query = db.Set<RiderProfile>().AsNoTracking()
            .Where(p => p.Status == RiderVerificationStatus.Verified);

        var trimmedCity = string.IsNullOrWhiteSpace(city) ? null : city.Trim().ToLower();
        if (trimmedCity is not null)
            query = query.Where(p => p.City.ToLower() == trimmedCity);

        return await query
            .Select(p => new VerifiedRiderEntry(
                p.Id, p.UserId, p.VehicleType.ToString(), p.City, p.IsOnline, p.LicenceExpiry))
            .ToListAsync(ct);
    }
}
