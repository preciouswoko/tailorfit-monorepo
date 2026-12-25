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
        const int maxAttempts = 3;
        IReadOnlyCollection<NotificationRead> pending = reads;
        for (var attempt = 1; pending.Count > 0; attempt++)
        {
            db.Set<NotificationRead>().AddRange(pending);
            try
            {
                await db.SaveChangesAsync(ct);
                return pending.Count;
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // A concurrent request wrote some of these first, so nothing from this batch was saved.
                // Drop the ones that are now read and save the rest, so a notification that arrived
                // between the two requests doesn't stay unread.
                foreach (var read in pending) db.Entry(read).State = EntityState.Detached;
                if (attempt == maxAttempts) return 0;

                var userId = pending.First().UserId;
                var ids = pending.Select(r => r.NotificationId).ToArray();
                var alreadyRead = (await ListReadIdsAsync(userId, ids, ct)).ToHashSet();
                pending = pending
                    .Where(r => !alreadyRead.Contains(r.NotificationId))
                    .Select(r => NotificationRead.Mark(r.NotificationId, r.UserId))
                    .ToArray();
            }
        }
        return 0;
    }
}

internal sealed class DeviceTokenRepository(TailorFitDbContext db) : IDeviceTokenRepository
{
    private DbSet<DeviceToken> Tokens => db.Set<DeviceToken>();

    public Task<DeviceToken?> FindAsync(string userId, string fcmToken, CancellationToken ct = default) =>
        Tokens.FirstOrDefaultAsync(d => d.UserId == userId && d.FcmToken == fcmToken, ct);

    public Task<DeviceToken?> FindByTokenAsync(string fcmToken, CancellationToken ct = default) =>
        Tokens.FirstOrDefaultAsync(d => d.FcmToken == fcmToken, ct);

    public async Task<IReadOnlyList<DeviceToken>> ListAsync(string userId, CancellationToken ct = default) =>
        await Tokens.AsNoTracking().Where(d => d.UserId == userId).ToListAsync(ct);

    public Task RemoveAsync(string fcmToken, CancellationToken ct = default) =>
        Tokens.Where(d => d.FcmToken == fcmToken).ExecuteDeleteAsync(ct);

    public void Add(DeviceToken token) => Tokens.Add(token);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
