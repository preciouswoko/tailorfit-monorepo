using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Application;

public interface IFreeTripRepository
{
    /// <summary>The customer's grants that still have trips and haven't expired, soonest expiry first, tracked.</summary>
    Task<IReadOnlyList<FreeTripGrant>> ListUsableGrantsAsync(string customerUserId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Monthly slots the customer holds this month (not released).</summary>
    Task<IReadOnlyList<int>> ListMonthlySlotsAsync(string customerUserId, string monthKey, CancellationToken ct = default);

    /// <summary>The free trips an order used and still holds, tracked.</summary>
    Task<IReadOnlyList<FreeTripUse>> ListHeldForOrderAsync(string orderId, CancellationToken ct = default);

    Task<FreeTripGrant?> FindGrantAsync(string grantId, CancellationToken ct = default);

    Task<IReadOnlyList<FreeTripGrant>> FindGrantsAsync(IReadOnlyCollection<string> grantIds, CancellationToken ct = default);

    Task<(IReadOnlyList<FreeTripGrant> Items, int Total)> SearchGrantsAsync(string? customerUserId, PageRequest page, CancellationToken ct = default);

    void Add(FreeTripGrant grant);

    void Add(FreeTripUse use);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>What a customer can use right now: monthly trips first, then admin grants, soonest expiry first.</summary>
public sealed record FreeTripAvailability(int MonthlyAllowance, IReadOnlyList<int> MonthlySlotsUsed, IReadOnlyList<FreeTripGrant> Grants)
{
    public int MonthlyLeft => Math.Max(0, MonthlyAllowance - MonthlySlotsUsed.Count);
    public int GrantedLeft => Grants.Sum(g => g.Remaining);
    public int TotalLeft => MonthlyLeft + GrantedLeft;

    /// <summary>The source of each of the next <paramref name="count"/> free trips, in the order they would be used.</summary>
    public IReadOnlyList<FreeTripSource> Next(int count) =>
        Enumerable.Repeat(FreeTripSource.Monthly, MonthlyLeft)
            .Concat(Enumerable.Repeat(FreeTripSource.Grant, GrantedLeft))
            .Take(count)
            .ToList();
}

public sealed class FreeTripAllowance(IFreeTripRepository freeTrips, IDeliverySettingsRepository settings)
{
    public async Task<FreeTripAvailability> AvailableAsync(string customerUserId, DateTimeOffset now, CancellationToken ct = default)
    {
        var allowance = ((await settings.FindAsync(ct)) ?? DeliverySettings.Default()).FreeTripsPerMonth;
        var slots = await freeTrips.ListMonthlySlotsAsync(customerUserId, FreeTripMonth.Key(now), ct);
        var grants = await freeTrips.ListUsableGrantsAsync(customerUserId, now, ct);
        return new FreeTripAvailability(allowance, slots, grants);
    }
}

/// <summary>Records and returns free trips for orders. See <see cref="IFreeTrips"/>.</summary>
public sealed class FreeTrips(IFreeTripRepository freeTrips, FreeTripAllowance allowance, TimeProvider clock) : IFreeTrips
{
    public const string ChangedMessage =
        "Your free trips changed while you were checking out. Please check the price again before you order.";

    public async Task<Result<bool>> StageAsync(
        string customerUserId, string orderId, IReadOnlyList<DeliveryTripQuote> trips, CancellationToken ct = default)
    {
        var free = trips.Where(t => t.FreeTrip is not null).ToList();
        if (free.Count == 0) return true;

        var now = clock.GetUtcNow();
        var available = await allowance.AvailableAsync(customerUserId, now, ct);
        var nextSlot = 1;
        var grants = available.Grants.ToList();
        foreach (var trip in free)
        {
            if (trip.FreeTrip == nameof(FreeTripSource.Monthly))
            {
                while (available.MonthlySlotsUsed.Contains(nextSlot)) nextSlot++;
                if (nextSlot > available.MonthlyAllowance) return Error.Conflict(ChangedMessage);
                freeTrips.Add(FreeTripUse.Monthly(orderId, customerUserId, trip.Kind, nextSlot++, now));
            }
            else
            {
                var grant = grants.FirstOrDefault(g => g.IsUsable(now));
                if (grant is null) return Error.Conflict(ChangedMessage);
                grant.Take(now);
                freeTrips.Add(FreeTripUse.FromGrant(orderId, customerUserId, trip.Kind, grant.Id, now));
            }
        }
        return true;
    }

    public async Task ReleaseAsync(string orderId, CancellationToken ct = default)
    {
        // A grant can change under us (another checkout or a revoke); read again and retry.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var held = await freeTrips.ListHeldForOrderAsync(orderId, ct);
            if (held.Count == 0) return;

            var now = clock.GetUtcNow();
            var grants = (await freeTrips.FindGrantsAsync(held.Where(u => u.GrantId is not null).Select(u => u.GrantId!).Distinct().ToList(), ct))
                .ToDictionary(g => g.Id);
            foreach (var use in held)
            {
                use.Release(now);
                if (use.GrantId is not null && grants.TryGetValue(use.GrantId, out var grant)) grant.GiveBack();
            }
            if (await freeTrips.TrySaveChangesAsync(ct)) return;
        }
        throw new InvalidOperationException($"Free trips for order {orderId} could not be given back.");
    }
}

public sealed class GetMyFreeTrips(FreeTripAllowance allowance, TimeProvider clock)
{
    public async Task<FreeTripsBalanceResponse> HandleAsync(string customerUserId, CancellationToken ct = default)
    {
        var a = await allowance.AvailableAsync(customerUserId, clock.GetUtcNow(), ct);
        return new FreeTripsBalanceResponse(
            a.MonthlyAllowance, Math.Min(a.MonthlyAllowance, a.MonthlySlotsUsed.Count), a.MonthlyLeft, a.GrantedLeft, a.TotalLeft,
            a.Grants.Select(g => new FreeTripGrantSummary(g.Id, g.Remaining, g.ExpiresAtUtc)).ToList());
    }
}

internal static class FreeTripGrantMapper
{
    public static FreeTripGrantResponse ToResponse(this FreeTripGrant g) => new(
        g.Id, g.CustomerUserId, g.Trips, g.Remaining, g.Reason, g.GrantedByUserId, g.GrantedAtUtc, g.ExpiresAtUtc,
        g.RevokedAtUtc, g.RevokedByUserId, g.RevokeReason);
}

/// <summary>An admin gives a customer free trips (audit-logged), and the customer is told.</summary>
public sealed class GrantFreeTrips(
    IFreeTripRepository freeTrips,
    IUserDirectory users,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<FreeTripGrantResponse>> HandleAsync(string adminUserId, GrantFreeTripsRequest request, CancellationToken ct = default)
    {
        var customerUserId = request.CustomerUserId?.Trim();
        if (string.IsNullOrEmpty(customerUserId)) return Error.Validation("customerUserId is required.");
        if (request.Trips is not { } trips || trips is < 1 or > FreeTripGrant.MaxTrips)
            return Error.Validation($"trips must be 1 to {FreeTripGrant.MaxTrips}.");
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");
        var now = clock.GetUtcNow();
        if (request.ExpiresAtUtc is { } expires && expires <= now) return Error.Validation("expiresAtUtc must be in the future.");
        if (await users.GetRoleAsync(customerUserId, ct) != "Customer") return Error.Validation("Free trips can only be given to a customer.");

        var grant = FreeTripGrant.Create(customerUserId, trips, request.Reason!, adminUserId, request.ExpiresAtUtc, now);
        freeTrips.Add(grant);
        if (!await freeTrips.TrySaveChangesAsync(ct)) return Error.Conflict("The grant could not be saved. Try again.");

        await audit.RecordAsync(adminUserId, AuditActions.FreeTripsGranted, AuditSubjectTypes.FreeTripGrant, grant.Id,
            $"customer={customerUserId}; trips={trips}; expires={grant.ExpiresAtUtc:O}; reason={grant.Reason}", ct);
        var until = grant.ExpiresAtUtc is { } e ? $" Use them by {e:d MMM yyyy}." : string.Empty;
        await notifications.NotifyUserAsync(customerUserId, "Customer", "Free delivery on us",
            $"Good news! We've added {trips} free delivery {(trips == 1 ? "trip" : "trips")} to your TailorFit account. " +
            $"They're used automatically at checkout, so you won't pay for those rider trips.{until}", ct: ct);
        return grant.ToResponse();
    }
}

public sealed class ListFreeTripGrants(IFreeTripRepository freeTrips)
{
    public async Task<PagedResponse<FreeTripGrantResponse>> HandleAsync(string? customerUserId, PageRequest page, CancellationToken ct = default)
    {
        var (items, total) = await freeTrips.SearchGrantsAsync(string.IsNullOrWhiteSpace(customerUserId) ? null : customerUserId.Trim(), page, ct);
        return new PagedResponse<FreeTripGrantResponse>(items.Select(g => g.ToResponse()).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Takes back a grant's unused trips (audit-logged). Trips already used on orders stay free.</summary>
public sealed class RevokeFreeTripGrant(IFreeTripRepository freeTrips, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<FreeTripGrantResponse>> HandleAsync(
        string adminUserId, string grantId, RevokeFreeTripGrantRequest request, CancellationToken ct = default)
    {
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");
        var grant = await freeTrips.FindGrantAsync(grantId, ct);
        if (grant is null) return Error.NotFound();
        if (grant.RevokedAtUtc is not null) return Error.Conflict("This grant is already revoked.");

        var unused = grant.Remaining;
        grant.Revoke(adminUserId, request.Reason!, clock.GetUtcNow());
        if (!await freeTrips.TrySaveChangesAsync(ct)) return Error.Conflict("The grant changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.FreeTripsRevoked, AuditSubjectTypes.FreeTripGrant, grant.Id,
            $"customer={grant.CustomerUserId}; unusedTrips={unused}; reason={grant.RevokeReason}", ct);
        return grant.ToResponse();
    }
}
