using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Riders.Application;

/// <summary>
/// Lists verified, eligible riders a customer can optionally choose as their preferred rider at checkout.
/// Excludes unverified, expired-licence, blacklisted and due-diligence-incomplete riders.
/// Never exposes private rider details such as phone, email, plate number, licence number or coordinates (NDPA).
/// </summary>
public sealed class ListAvailableRiders(
    IRiderDirectory riders,
    IDueDiligence dueDiligence,
    IBlacklist blacklist,
    IUserDirectory users,
    IOrderWorkflow orders,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<AvailableRiderSummary>> HandleAsync(
        string customerUserId, string? city = null, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var verified = await riders.ListVerifiedAsync(city, ct);
        var nonExpired = verified
            .Where(r => r.LicenceExpiry is null || r.LicenceExpiry.Value >= today)
            .ToList();
        if (nonExpired.Count == 0) return [];

        var userIds = nonExpired.Select(r => r.UserId).Distinct().ToList();
        var contacts = (await users.GetContactsAsync(userIds, ct))
            .ToDictionary(c => c.UserId, StringComparer.Ordinal);
        var completedByRider = await orders.CountCompletedOrdersByRiderUserAsync(customerUserId, ct);

        var results = new List<AvailableRiderSummary>(nonExpired.Count);
        foreach (var rider in nonExpired)
        {
            if (!contacts.TryGetValue(rider.UserId, out var contact)) continue;
            if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct)) continue;
            if (!await dueDiligence.CanRiderGoOnlineAsync(rider.UserId, ct)) continue;

            var displayName = string.IsNullOrWhiteSpace(contact.FullName)
                ? "TailorFit Rider"
                : contact.FullName.Trim();
            completedByRider.TryGetValue(rider.UserId, out var completedWithCustomer);

            results.Add(new AvailableRiderSummary(
                rider.RiderId,
                displayName,
                rider.VehicleType,
                rider.City,
                rider.IsOnline,
                completedWithCustomer));
        }

        return results
            .OrderByDescending(r => r.CompletedTripsWithYou)
            .ThenByDescending(r => r.IsOnline)
            .ThenBy(r => r.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.RiderId, StringComparer.Ordinal)
            .ToList();
    }
}
