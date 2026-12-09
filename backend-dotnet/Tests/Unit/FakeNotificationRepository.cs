using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Api.Tests.Unit;

/// <summary>In-memory repository that mirrors the real visibility, per-user read and unique-key rules.</summary>
internal sealed class FakeNotificationRepository(params NotificationRecord[] seed) : INotificationRepository
{
    private readonly List<NotificationRecord> records = [.. seed];
    private readonly List<NotificationRead> reads = [];

    public int ReadRowCount => reads.Count;

    public Task AddAsync(NotificationRecord record, CancellationToken ct = default)
    {
        records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<NotificationRecord>> ListVisibleToAsync(
        string userId, string role, int limit, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<NotificationRecord>>(records
            .Where(n => IsVisible(n, userId, role))
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(limit)
            .ToList());

    public Task<IReadOnlyList<string>> ListReadIdsAsync(
        string userId, IReadOnlyCollection<string> notificationIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(reads
            .Where(r => r.UserId == userId && notificationIds.Contains(r.NotificationId))
            .Select(r => r.NotificationId)
            .ToList());

    public Task<NotificationRecord?> FindVisibleToAsync(
        string notificationId, string userId, string role, CancellationToken ct = default) =>
        Task.FromResult(records.FirstOrDefault(n => n.Id == notificationId && IsVisible(n, userId, role)));

    public Task<bool> IsReadAsync(string notificationId, string userId, CancellationToken ct = default) =>
        Task.FromResult(reads.Any(r => r.NotificationId == notificationId && r.UserId == userId));

    public Task AddReadAsync(NotificationRead read, CancellationToken ct = default)
    {
        reads.Add(read);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListUnreadVisibleIdsAsync(
        string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(records
            .Where(n => IsVisible(n, userId, role) && !IsRead(n.Id, userId))
            .Select(n => n.Id)
            .ToList());

    public Task<int> AddReadsAsync(IReadOnlyCollection<NotificationRead> batch, CancellationToken ct = default)
    {
        var added = 0;
        foreach (var read in batch.Where(read => !IsRead(read.NotificationId, read.UserId)))
        {
            reads.Add(read);
            added++;
        }
        return Task.FromResult(added);
    }

    private bool IsRead(string notificationId, string userId) =>
        reads.Any(r => r.NotificationId == notificationId && r.UserId == userId);

    private static bool IsVisible(NotificationRecord notification, string userId, string role) =>
        notification.UserId == userId
        || (notification.UserId == null
            && (notification.TargetRole == TargetRoles.All || notification.TargetRole == role));
}
