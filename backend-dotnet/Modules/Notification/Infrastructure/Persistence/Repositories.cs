using Microsoft.EntityFrameworkCore;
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
