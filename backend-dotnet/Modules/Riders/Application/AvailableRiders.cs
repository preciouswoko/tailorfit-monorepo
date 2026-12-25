using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Riders.Application;

/// <summary>
/// Lists verified, eligible riders a customer can optionally choose as their preferred rider at checkout.
/// Excludes unverified, expired-licence, blacklisted and due-diligence-incomplete riders.
/// Only the delivery city's riders, at most <see cref="MaxRiders"/>, by first name and last initial.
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
    public const int MaxRiders = 20;

    public async Task<IReadOnlyList<AvailableRiderSummary>> HandleAsync(
        string customerUserId, string? city, CancellationToken ct = default)
    {
        // Without a city this would list every rider on the platform.
        if (string.IsNullOrWhiteSpace(city)) return [];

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

        // The checks below cost several lookups per rider, so the best candidates go first and the list stops when full.
        var ranked = nonExpired
            .Where(r => contacts.ContainsKey(r.UserId))
            .Select(r => (Rider: r, Contact: contacts[r.UserId], CompletedTrips: completedByRider.GetValueOrDefault(r.UserId)))
            .OrderByDescending(r => r.CompletedTrips)
            .ThenByDescending(r => r.Rider.IsOnline)
            .ThenBy(r => r.Contact.FullName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Rider.RiderId, StringComparer.Ordinal);

        var results = new List<AvailableRiderSummary>(MaxRiders);
        foreach (var (rider, contact, completedTrips) in ranked)
        {
            if (results.Count == MaxRiders) break;
            if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct)) continue;
            if (!await dueDiligence.CanRiderGoOnlineAsync(rider.UserId, ct)) continue;

            results.Add(new AvailableRiderSummary(
                rider.RiderId, ShortName(contact.FullName), rider.VehicleType, rider.City, rider.IsOnline, completedTrips));
        }
        return results;
    }

    /// <summary>First name and last initial ("Tunde A."): enough to recognise a rider, not enough to look them up.</summary>
    private static string ShortName(string? fullName)
    {
        var parts = fullName?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        return parts.Length switch
        {
            0 => "TailorFit Rider",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}."
        };
    }
}
