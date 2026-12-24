using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Domain;

namespace TailorFit.Modules.Dispatch.Application;

public interface IDeliveryLegRepository
{
    /// <summary>The trip with its offers and handovers, tracked for changes.</summary>
    Task<DeliveryLeg?> FindAsync(string legId, CancellationToken ct = default);

    /// <summary>The trip an offer belongs to, tracked for changes.</summary>
    Task<DeliveryLeg?> FindByOfferAsync(string offerId, CancellationToken ct = default);

    /// <summary>Every trip of an order, cancelled ones included, tracked for changes.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>Trips whose live offer ran out or that are due another search, oldest first.</summary>
    Task<IReadOnlyList<string>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken ct = default);

    /// <summary>Of these riders, those already holding a live offer or an assigned trip.</summary>
    Task<IReadOnlySet<string>> BusyRiderIdsAsync(IReadOnlyCollection<string> riderIds, CancellationToken ct = default);

    /// <summary>Trips with a live offer to this rider, untracked.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListOfferedToAsync(string riderUserId, CancellationToken ct = default);

    /// <summary>Trips this rider holds or held, newest first, untracked.</summary>
    Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> ListForRiderAsync(
        string riderUserId, IReadOnlyCollection<LegStatus> statuses, PageRequest page, CancellationToken ct = default);

    /// <summary>All trips, optionally in one status and for one order, newest first, untracked.</summary>
    Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> SearchAsync(
        LegStatus? status, string? orderId, PageRequest page, CancellationToken ct = default);

    /// <summary>Trips completed at or after <paramref name="since"/> with a rider, oldest first, untracked.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListCompletedSinceAsync(DateTimeOffset since, int limit, CancellationToken ct = default);

    /// <summary>Trips this rider is carrying now, tracked.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListActiveForRiderAsync(string riderUserId, CancellationToken ct = default);

    /// <summary>Open trips whose goods this rider still has although the trip was given to someone else, untracked.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListGoodsHeldByAsync(string riderUserId, CancellationToken ct = default);

    /// <summary>
    /// Ids of assigned trips no alert went out for, where the goods weren't collected since <paramref name="assignedBefore"/>
    /// or were collected before <paramref name="collectedBefore"/> and never handed over; oldest first.
    /// </summary>
    Task<IReadOnlyList<string>> ListStalledAsync(
        DateTimeOffset assignedBefore, DateTimeOffset collectedBefore, int limit, CancellationToken ct = default);

    /// <summary>Trips whose verified handover hasn't reached the order yet, oldest first, tracked.</summary>
    Task<IReadOnlyList<DeliveryLeg>> ListOrderMovesDueAsync(int limit, CancellationToken ct = default);

    /// <summary>Distinct order ids that currently have an open trip (Searching, Offered or Assigned), oldest first.</summary>
    Task<IReadOnlyList<string>> ListOpenOrderIdsAsync(int limit, int skip = 0, CancellationToken ct = default);

    /// <summary>Count of trips actively waiting for a rider now (excluding trips awaiting customer or scheduled for later).</summary>
    Task<int> CountUnassignedAsync(DateTimeOffset now, CancellationToken ct = default) => Task.FromResult(0);

    void Add(DeliveryLeg leg);

    /// <summary>Saves, or returns false when another request changed the trip, or planned the same trip, first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface ICustomerHandoverSettingsRepository
{
    /// <summary>The customer's settings, tracked, or null when they never changed them (the PIN is then on).</summary>
    Task<CustomerHandoverSettings?> FindAsync(string customerUserId, CancellationToken ct = default);

    void Add(CustomerHandoverSettings settings);

    /// <summary>Saves, or returns false when another request saved the same customer's settings first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class DispatchMessages
{
    public const string ChangedConcurrently = "This trip was changed by another request. Reload and try again.";
    public const string OfferClosed = "Sorry, this job is no longer available. It may have timed out or gone to another rider.";
    public const string NotAvailable = "Go online to take jobs. Only verified riders who are online can accept a job.";
}

internal static class WireEnum
{
    public static bool TryParse<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out result);
    }

    public static string Names<T>() where T : struct, Enum => string.Join(", ", Enum.GetNames<T>());
}

internal static class Money
{
    /// <summary>Kobo as naira for people: 450000 becomes "₦4,500".</summary>
    public static string Naira(long minor) =>
        minor % 100 == 0 ? $"₦{minor / 100:N0}" : $"₦{minor / 100m:N2}";

    public static string Km(long meters) => $"{meters / 1000.0:0.#} km";
}
