using System.Reflection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Orders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T41: handover photos go 90 days after their order ended, unless the order is still open or held as evidence.</summary>
public class HandoverPhotoRetentionTests
{
    private static readonly DateTimeOffset Now = new(2027, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LongAgo = Now.AddDays(-200);

    [Fact]
    public async Task Photos_of_orders_that_ended_over_90_days_ago_are_deleted_and_the_rest_are_kept()
    {
        var store = new FakeStore(
            Photo("H1", "ORD-OLD-DONE"), Photo("H2", "ORD-OLD-CANCELLED"), Photo("H3", "ORD-RECENT"),
            Photo("H4", "ORD-RUNNING"), Photo("H5", "ORD-DISPUTED"), Photo("H6", "ORD-TICKET"), Photo("H7", "ORD-UNKNOWN"));
        var orders = Orders(
            Order("ORD-OLD-DONE", "Completed", Now.AddDays(-91)),
            Order("ORD-OLD-CANCELLED", "Cancelled", Now.AddDays(-120)),
            Order("ORD-RECENT", "Completed", Now.AddDays(-89)),
            Order("ORD-RUNNING", "Sewing", Now.AddDays(-150)),
            Order("ORD-DISPUTED", "Disputed", Now.AddDays(-150)),
            Order("ORD-TICKET", "Completed", Now.AddDays(-150)));
        var storage = new InMemoryObjectStorage();
        var sweep = new HandoverPhotoRetentionSweep([store], orders, [new FixedHold("ORD-TICKET")], storage);

        var deleted = await sweep.RunAsync(Now);

        Assert.Equal(2, deleted);
        Assert.Equal(["H1", "H2"], store.Deleted.Order());
        Assert.Equal(["handovers/H1.jpg", "handovers/H2.jpg"], storage.DeletedKeys.Order());
    }

    [Fact]
    public async Task Kept_photos_at_the_front_never_stop_later_ones_from_being_deleted()
    {
        var kept = Enumerable.Range(0, HandoverPhotoRetentionSweep.BatchSize).Select(i => Photo($"K{i:000}", "ORD-RUNNING", i)).ToList();
        var store = new FakeStore([.. kept, Photo("ZDUE", "ORD-DONE", 500)]);
        var orders = Orders(Order("ORD-RUNNING", "Sewing", LongAgo), Order("ORD-DONE", "Completed", LongAgo));

        var deleted = await new HandoverPhotoRetentionSweep([store], orders, [], new InMemoryObjectStorage()).RunAsync(Now);

        Assert.Equal(1, deleted);
        Assert.Equal(["ZDUE"], store.Deleted);
    }

    private static HandoverPhoto Photo(string id, string orderId, int minutes = 0) =>
        new(id, orderId, $"handovers/{id}.jpg", LongAgo.AddMinutes(minutes));

    private static OrderPaymentInfo Order(string id, string status, DateTimeOffset changed) =>
        new(id, "CUS", "TLR", "Agbada", status, true, 1, "NGN", 1, 0, null, LastChangedAtUtc: changed);

    private static IOrderWorkflow Orders(params OrderPaymentInfo[] orders)
    {
        var proxy = DispatchProxy.Create<IOrderWorkflow, OrdersProxy>();
        ((OrdersProxy)(object)proxy).Orders = orders;
        return proxy;
    }

    /// <summary>Answers only the one call the sweep makes.</summary>
    public class OrdersProxy : DispatchProxy
    {
        public IReadOnlyList<OrderPaymentInfo> Orders { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IOrderWorkflow.FindManyForPaymentAsync)) throw new NotSupportedException(targetMethod?.Name);
            var ids = (IReadOnlyCollection<string>)args![0]!;
            return Task.FromResult<IReadOnlyList<OrderPaymentInfo>>(Orders.Where(o => ids.Contains(o.OrderId)).ToList());
        }
    }

    private sealed class FixedHold(params string[] held) : IHandoverPhotoHold
    {
        public Task<IReadOnlySet<string>> HeldOrderIdsAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(orderIds.Intersect(held).ToHashSet());
    }

    private sealed class FakeStore(params HandoverPhoto[] photos) : IHandoverPhotoStore
    {
        private readonly List<HandoverPhoto> _photos = [.. photos];
        public List<string> Deleted { get; } = [];

        public Task<IReadOnlyList<HandoverPhoto>> ListAsync(
            DateTimeOffset recordedBefore, HandoverPhotoCursor? after, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<HandoverPhoto>>(_photos
                .Where(p => p.RecordedAtUtc < recordedBefore)
                .Where(p => after is null || p.RecordedAtUtc > after.RecordedAtUtc
                    || (p.RecordedAtUtc == after.RecordedAtUtc && string.CompareOrdinal(p.HandoverId, after.HandoverId) > 0))
                .OrderBy(p => p.RecordedAtUtc).ThenBy(p => p.HandoverId, StringComparer.Ordinal)
                .Take(limit)
                .ToList());

        public Task MarkDeletedAsync(IReadOnlyCollection<string> handoverIds, DateTimeOffset now, CancellationToken ct = default)
        {
            Deleted.AddRange(handoverIds);
            _photos.RemoveAll(p => handoverIds.Contains(p.HandoverId));
            return Task.CompletedTask;
        }
    }
}
