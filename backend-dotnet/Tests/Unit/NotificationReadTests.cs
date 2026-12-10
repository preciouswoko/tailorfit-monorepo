using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class NotificationReadTests
{
    [Fact]
    public async Task A_role_wide_broadcast_read_by_one_customer_stays_unread_for_another()
    {
        var broadcast = NotificationRecord.ForRole("Customer", "New scan tips", "Read me");
        var repository = new FakeNotificationRepository(broadcast);
        var markRead = new MarkNotificationRead(repository);
        var listMine = new ListMyNotifications(repository);

        var marked = await markRead.HandleAsync("USR-A", "Customer", broadcast.Id);
        var alice = await listMine.HandleAsync("USR-A", "Customer");
        var bob = await listMine.HandleAsync("USR-B", "Customer");

        Assert.True(marked.IsSuccess);
        Assert.True(Assert.Single(alice).Read);
        Assert.False(Assert.Single(bob).Read);
    }

    [Fact]
    public async Task Marking_the_same_notification_twice_succeeds_and_stores_one_row()
    {
        var broadcast = NotificationRecord.ForRole("Customer", "New scan tips", "Read me");
        var repository = new FakeNotificationRepository(broadcast);
        var markRead = new MarkNotificationRead(repository);

        var first = await markRead.HandleAsync("USR-A", "Customer", broadcast.Id);
        var second = await markRead.HandleAsync("USR-A", "Customer", broadcast.Id);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(1, repository.ReadRowCount);
    }

    [Fact]
    public async Task A_tailor_cannot_mark_a_customer_only_notification()
    {
        var broadcast = NotificationRecord.ForRole("Customer", "Customer only", "Body");
        var repository = new FakeNotificationRepository(broadcast);

        var result = await new MarkNotificationRead(repository).HandleAsync("USR-T", "Tailor", broadcast.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Equal(0, repository.ReadRowCount);
    }

    [Fact]
    public async Task A_user_cannot_mark_another_users_direct_notification()
    {
        var direct = NotificationRecord.ForUser("USR-B", "Customer", "Private", "Body");
        var repository = new FakeNotificationRepository(direct);

        var result = await new MarkNotificationRead(repository).HandleAsync("USR-A", "Customer", direct.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Equal(0, repository.ReadRowCount);
    }
}
