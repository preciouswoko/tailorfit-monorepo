using Microsoft.EntityFrameworkCore;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Infrastructure.Persistence;

internal sealed class NotificationRepository(TailorFitDbContext db) : INotificationRepository
{
    public async Task AddAsync(NotificationRecord record, CancellationToken ct = default)
    {
        db.Set<NotificationRecord>().Add(record);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<NotificationRecord>> ListVisibleToAsync(string userId, string role, int limit, CancellationToken ct = default) =>
        await db.Set<NotificationRecord>().AsNoTracking()
            .Where(n => n.UserId == userId || (n.UserId == null && (n.TargetRole == TargetRoles.All || n.TargetRole == role)))
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListReadIdsAsync(
        string userId, IReadOnlyCollection<string> notificationIds, CancellationToken ct = default)
    {
        if (notificationIds.Count == 0) return [];

        return await db.Set<NotificationRead>().AsNoTracking()
            .Where(r => r.UserId == userId && notificationIds.Contains(r.NotificationId))
            .Select(r => r.NotificationId)
            .ToListAsync(ct);
    }

    public Task<NotificationRecord?> FindVisibleToAsync(
        string notificationId, string userId, string role, CancellationToken ct = default) =>
        db.Set<NotificationRecord>()
            .Where(n => n.Id == notificationId
                && (n.UserId == userId || (n.UserId == null && (n.TargetRole == TargetRoles.All || n.TargetRole == role))))
            .FirstOrDefaultAsync(ct);

    public Task<bool> IsReadAsync(string notificationId, string userId, CancellationToken ct = default) =>
        db.Set<NotificationRead>().AnyAsync(r => r.NotificationId == notificationId && r.UserId == userId, ct);

    public async Task AddReadAsync(NotificationRead read, CancellationToken ct = default)
    {
        db.Set<NotificationRead>().Add(read);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another request marked it read first; the end state is the same.
            db.Entry(read).State = EntityState.Detached;
        }
    }

    public async Task<IReadOnlyList<string>> ListUnreadVisibleIdsAsync(
        string userId, string role, CancellationToken ct = default) =>
        await db.Set<NotificationRecord>().AsNoTracking()
            .Where(n => (n.UserId == userId || (n.UserId == null && (n.TargetRole == TargetRoles.All || n.TargetRole == role)))
                && !db.Set<NotificationRead>().Any(r => r.NotificationId == n.Id && r.UserId == userId))
            .Select(n => n.Id)
            .ToListAsync(ct);

    public async Task<int> AddReadsAsync(
        IReadOnlyCollection<NotificationRead> reads, CancellationToken ct = default)
    {
        if (reads.Count == 0) return 0;

        db.Set<NotificationRead>().AddRange(reads);
        try
        {
            await db.SaveChangesAsync(ct);
            return reads.Count;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent request wrote some of these first. Nothing from this batch was saved.
            foreach (var read in reads) db.Entry(read).State = EntityState.Detached;
            return 0;
        }
    }
}

internal sealed class DeviceTokenRepository(TailorFitDbContext db) : IDeviceTokenRepository
{
    private DbSet<DeviceToken> Tokens => db.Set<DeviceToken>();

    public Task<DeviceToken?> FindAsync(string userId, string fcmToken, CancellationToken ct = default) =>
        Tokens.FirstOrDefaultAsync(d => d.UserId == userId && d.FcmToken == fcmToken, ct);

    public async Task<IReadOnlyList<string>> ListTokensAsync(string userId, CancellationToken ct = default) =>
        await Tokens.AsNoTracking().Where(d => d.UserId == userId).Select(d => d.FcmToken).ToListAsync(ct);

    public void Add(DeviceToken token) => Tokens.Add(token);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
