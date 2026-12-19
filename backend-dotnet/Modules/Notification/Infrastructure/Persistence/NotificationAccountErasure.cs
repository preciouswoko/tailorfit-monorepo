using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Infrastructure.Persistence;

/// <summary>Account deletion (T41b): the user's notifications, read marks, push tokens and pop-up answers all go.</summary>
internal sealed class NotificationAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.Set<NotificationRead>().Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<NotificationRecord>().Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<DeviceToken>().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<PopupDismissal>().Where(d => d.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<PopupResponse>().Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
