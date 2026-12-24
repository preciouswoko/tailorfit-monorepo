using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>What dispatch and payments need to know about fabric going home after a cancellation.</summary>
public sealed class FabricReturns(IOrderRepository orders, IOrderQueries queries, IObjectStorage storage, TimeProvider clock) : IFabricReturns
{
    public async Task<bool> NeedsPhotoAsync(string orderId, CancellationToken ct = default) =>
        storage.IsConfigured && await orders.FindAsync(orderId, ct) is { FabricReturn.IsWaiting: true, HasFabricReturnPhoto: false };

    public async Task RecordCollectedAsync(string orderId, CancellationToken ct = default)
    {
        // A conflicting save is tried once more; the rider's own trip record already proves the collection.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var order = await orders.FindAsync(orderId, ct);
            if (order is not { FabricReturn.CollectedAtUtc: null }) return;
            order.RecordFabricCollected(clock.GetUtcNow());
            if (await orders.TrySaveChangesAsync(ct)) return;
        }
    }

    public Task<string?> FindHeldBackOrderAsync(string tailorUserId, CancellationToken ct = default) =>
        queries.FindHeldBackFabricAsync(tailorUserId, ct);
}

/// <summary>The tailor photographs the fabric before a rider takes it home, so everyone can see the state it left in.</summary>
public sealed class AddFabricReturnPhoto(
    IOrderRepository orders, OrderPhotoUploads photos, OrderTimelines timelines, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string tailorUserId, string orderId, FabricReturnPhotoRequest request, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.TailorUserId != tailorUserId) return Error.NotFound();
        if (order.FabricReturn is not { IsWaiting: true }) return Error.Conflict("This order has no fabric waiting to go back.");

        var photo = await photos.CheckAsync(order, OrderPhotoKind.FabricReturn, request.PhotoKey,
            "Send the photo of the customer's fabric (photoKey).", ct);
        if (!photo.IsSuccess) return photo.Error!;
        if (!order.AddPhoto(OrderPhotoKind.FabricReturn, photo.Value!.Key!, clock.GetUtcNow())) return Error.Conflict(OrderMessages.TooManyPhotos);
        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Your fabric is ready to come home",
            $"The tailor took a photo of your fabric from \"{order.Title}\". A rider will bring it back to you. Open the order to see the photo.",
            link: new NotificationLink(order.Id), ct: ct);
        return await timelines.DescribeAsync(order, OrderActor.Tailor, ct);
    }
}

/// <summary>
/// An admin steps in on fabric that hasn't come back: pauses the tailor's payouts until a rider collects it, or closes the
/// return when it was settled another way (lost, or given back by hand). Audit-logged.
/// </summary>
public sealed class ChangeFabricReturn(
    IOrderRepository orders, OrderTimelines timelines, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public const string PausePayouts = "PausePayouts";
    public const string Close = "Close";

    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string adminUserId, string orderId, ChangeFabricReturnRequest request, CancellationToken ct = default)
    {
        var action = new[] { PausePayouts, Close }.FirstOrDefault(a => a.Equals(request.Action?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (action is null) return Error.Validation($"action must be {PausePayouts} or {Close}.");
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > Order.MaxReasonLength)
            return Error.Validation($"Give a reason of at most {Order.MaxReasonLength} characters.");

        var order = await orders.FindAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        var now = clock.GetUtcNow();
        var changed = action == Close ? order.CloseFabricReturn(now) : order.HoldFabricReturn(now);
        if (!changed)
            return Error.Conflict(action == Close
                ? "This order has no fabric waiting to go back."
                : "There is no fabric waiting to go back, or the tailor's payouts are already paused for it.");
        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        await audit.RecordAsync(adminUserId, action == Close ? AuditActions.FabricReturnClosed : AuditActions.FabricReturnPayoutsPaused,
            AuditSubjectTypes.Order, order.Id, reason, ct);
        var (title, body) = action == Close
            ? ("Fabric return closed", $"Our team has closed the fabric return for \"{order.Title}\". Any payouts paused because of it will go out.")
            : FabricReturnSweep.PausedNotice(order);
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", title, body, link: new NotificationLink(order.Id), ct: ct);
        return await timelines.DescribeAsync(order, OrderActor.Admin, ct);
    }
}

/// <summary>
/// Runs hourly. A day before a tailor's time to give back fabric is up they are reminded. When it is up and they never
/// photographed it, their payouts pause and admins are told. If they did photograph it, the fabric is ready and only a
/// rider is missing, so admins are told and nobody's pay is touched.
/// </summary>
public sealed class FabricReturnSweep(
    IOrderRepository orders, IOrderQueries queries, INotificationPublisher notifications, ILogger<FabricReturnSweep> logger)
{
    private const int BatchSize = 100;
    private const int ReminderLevel = 1;
    private const int DueLevel = 2;
    public static readonly TimeSpan RemindBefore = TimeSpan.FromHours(24);

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var sent = 0;
        foreach (var (dueBefore, level) in new[] { (now, DueLevel), (now + RemindBefore, ReminderLevel) })
        {
            foreach (var id in await queries.ListFabricReturnsDueAsync(dueBefore, level, BatchSize, ct))
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = id });
                try
                {
                    if (await HandleAsync(id, level, now, ct)) sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not check the fabric return of order {OrderId}; will retry next run.", id);
                }
            }
        }
        return sent;
    }

    private async Task<bool> HandleAsync(string orderId, int level, DateTimeOffset now, CancellationToken ct)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is not { FabricReturn.IsWaiting: true } || !order.Remind(level)) return false;
        var paused = level == DueLevel && !order.HasFabricReturnPhoto && order.HoldFabricReturn(now);
        if (!await orders.TrySaveChangesAsync(ct)) return false;

        var link = new NotificationLink(order.Id);
        if (level == ReminderLevel)
        {
            if (!order.HasFabricReturnPhoto)
                await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Give back the customer's fabric",
                    $"Take a photo of the fabric for \"{order.Title}\" and have it ready for the rider by {order.FabricReturn!.DueAtUtc:d MMM yyyy HH:mm} UTC. " +
                    "After that your payouts pause until it is collected.", link: link, ct: ct);
            return true;
        }

        if (paused)
        {
            var (title, body) = PausedNotice(order);
            await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", title, body, link: link, ct: ct);
        }
        await notifications.NotifyRoleAsync("Admin", "Fabric not returned",
            paused
                ? $"Order {order.Id}: the tailor hasn't made the customer's fabric ready in {Order.FabricReturnTime.TotalHours:0} hours. Their payouts are paused until it is collected. Please call them."
                : $"Order {order.Id}: the tailor photographed the customer's fabric, but no rider has collected it in {Order.FabricReturnTime.TotalHours:0} hours. Check the trip, or pause the tailor's payouts if they are refusing.",
            link: link, ct: ct);
        return true;
    }

    internal static (string Title, string Body) PausedNotice(Order order) => ("Payouts paused",
        $"We've paused your payouts because the customer's fabric for \"{order.Title}\" hasn't gone back. They start again as soon as a rider collects it.");
}
