using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class MarkAllNotificationsReadTests
{
    [Fact]
    public async Task A_customer_broadcast_marked_by_one_customer_stays_unread_for_another()
    {
        var broadcast = NotificationRecord.ForRole("Customer", "New scan tips", "Read me");
        var repository = new FakeNotificationRepository(broadcast);
        var markAll = new MarkAllNotificationsRead(repository);
        var listMine = new ListMyNotifications(repository);

        var marked = await markAll.HandleAsync("USR-A", "Customer");
        var alice = await listMine.HandleAsync("USR-A", "Customer");
        var bob = await listMine.HandleAsync("USR-B", "Customer");

        Assert.Equal(1, marked);
        Assert.True(Assert.Single(alice).Read);
        Assert.False(Assert.Single(bob).Read);
    }

    [Fact]
    public async Task A_tailor_only_broadcast_is_untouched_when_a_customer_marks_all()
    {
        var customerBroadcast = NotificationRecord.ForRole("Customer", "Customer only", "Read me");
        var tailorBroadcast = NotificationRecord.ForRole("Tailor", "Tailor only", "Not for customers");
        var repository = new FakeNotificationRepository(customerBroadcast, tailorBroadcast);

        var marked = await new MarkAllNotificationsRead(repository).HandleAsync("USR-A", "Customer");
        var tailorInbox = await new ListMyNotifications(repository).HandleAsync("USR-T", "Tailor");

        Assert.Equal(1, marked);
        Assert.Equal(1, repository.ReadRowCount);
        Assert.False(Assert.Single(tailorInbox).Read);
    }

    [Fact]
    public async Task Marking_all_twice_writes_nothing_the_second_time()
    {
        var broadcast = NotificationRecord.ForRole(TargetRoles.All, "Everyone", "Read me");
        var repository = new FakeNotificationRepository(broadcast);
        var markAll = new MarkAllNotificationsRead(repository);

        var first = await markAll.HandleAsync("USR-A", "Customer");
        var second = await markAll.HandleAsync("USR-A", "Customer");

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(1, repository.ReadRowCount);
    }
}
