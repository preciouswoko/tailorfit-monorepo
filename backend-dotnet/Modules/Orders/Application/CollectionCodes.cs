using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// Proof that the customer really collected their garment from the tailor: the tailor enters the 4-digit code the customer
/// reads out, as riders do. Customers can turn codes off (<see cref="ICollectionCodeSetting"/>), which applies at once.
/// </summary>
public sealed class CollectionCodes(
    IOrderRepository orders, ICollectionCodeSetting setting, INotificationPublisher notifications, TimeProvider clock)
{
    /// <summary>What this viewer may know about collecting the order, or null when it isn't waiting to be collected.</summary>
    public async Task<CollectionResponse?> DescribeAsync(Order order, OrderActor viewer, CancellationToken ct = default)
    {
        if (!IsWaiting(order)) return null;
        var required = await setting.CustomerRequiresPinAsync(order.CustomerUserId, ct);
        return new CollectionResponse(required, required && viewer == OrderActor.Customer ? order.CollectionCode : null);
    }

    /// <summary>
    /// Null when the tailor may record the collection, otherwise why not. Orders this rule isn't about (someone else's,
    /// carried by a rider, not ready) also pass: the state machine answers for those.
    /// </summary>
    public async Task<Error?> CheckAsync(string orderId, string tailorUserId, string? code, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.TailorUserId != tailorUserId || !IsWaiting(order)) return null;
        if (!await setting.CustomerRequiresPinAsync(order.CustomerUserId, ct)) return null;
        if (string.IsNullOrWhiteSpace(code))
            return Error.Validation("Ask the customer for the 4-digit collection code in their TailorFit app (collectionCode). Update your app if you can't enter it.");

        var now = clock.GetUtcNow();
        var result = order.CheckCollectionCode(code, now);
        if (result == CollectionCodeResult.Verified) return null;
        if (result == CollectionCodeResult.Locked) return Paused(order, now);

        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);
        if (result == CollectionCodeResult.CodeReplaced)
        {
            await TellCodeReplacedAsync(order, ct);
            return Paused(order, now);
        }

        var left = Order.MaxCollectionAttempts - order.CollectionCodeFailures;
        return Error.Validation($"That code doesn't match. Ask the customer to read out the 4-digit code in their TailorFit app. {left} {(left == 1 ? "try" : "tries")} left.");
    }

    private static bool IsWaiting(Order order) => order.IsSelfPickup && order.Status == OrderStatus.ReadyForPickup;

    private static Error Paused(Order order, DateTimeOffset now)
    {
        var minutes = (int)Math.Ceiling((order.CollectionLockedUntilUtc!.Value - now).TotalMinutes);
        return Error.TooManyRequests(
            $"Too many wrong codes. The customer has a new code. Try again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");
    }

    /// <summary>The customer is told the code changed (never the code itself, which stays in the app); admins hear of it.</summary>
    private async Task TellCodeReplacedAsync(Order order, CancellationToken ct)
    {
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "New collection code",
            $"The wrong collection code was entered too many times for \"{order.Title}\", so we've made a new one. Open the order to see it. " +
            "Only read it out once you have the garment.", link: new NotificationLink(order.Id), ct: ct);
        await notifications.NotifyRoleAsync("Admin", "Collection code locked",
            $"The tailor entered too many wrong collection codes on order {order.Id}. The code was replaced.",
            link: new NotificationLink(order.Id), ct: ct);
    }
}
