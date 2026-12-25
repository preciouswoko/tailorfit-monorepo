using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class PreferredRiderDispatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static DeliveryLeg PlanLeg(string? preferredRiderId = null) => DeliveryLeg.Plan(
        new LegPlan(
            "ORD-1", LegKind.MaterialPickup, 6.5, 3.4, "Lekki", 6.45, 3.39, "Victoria Island",
            12_000, 2_300_00, 9_000, "NGN", PreferredRiderId: preferredRiderId),
        Now);

    [Fact]
    public async Task Preferred_rider_is_offered_first_even_when_not_the_nearest_rider()
    {
        var preferred = new RiderReference("RDR-PREF", "USR-PREF", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var nearest = new RiderReference("RDR-NEAR", "USR-NEAR", true, true, "Motorcycle", new DateOnly(2030, 1, 1));

        var matcher = CreateMatcher(
            riders: [preferred, nearest],
            nearby: [new NearbyRider("RDR-NEAR", 6.5, 3.4, 0.2), new NearbyRider("RDR-PREF", 6.55, 3.45, 7.8)]);
        var leg = PlanLeg("RDR-PREF");

        var chosen = await matcher.FindAsync(leg, new HashSet<string>());

        Assert.NotNull(chosen);
        Assert.Equal("RDR-PREF", chosen!.RiderId);
    }

    [Fact]
    public async Task Preferred_rider_offer_notification_notes_customer_request()
    {
        var preferred = new RiderReference("RDR-PREF", "USR-PREF", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var legs = new StubLegRepo();
        var notifications = new RecordingNotifications();
        var matcher = CreateMatcher(riders: [preferred], nearby: [new NearbyRider("RDR-PREF", 6.51, 3.41, 1.6)], legs: legs);
        var dispatcher = new LegDispatcher(legs, matcher, notifications);
        var leg = PlanLeg("RDR-PREF");

        var offered = await dispatcher.TryOfferAsync(leg, Now);

        Assert.True(offered);
        Assert.Equal("RDR-PREF", leg.PendingOffer!.RiderId);
        var note = Assert.Single(notifications.Sent);
        Assert.Equal("USR-PREF", note.UserId);
        Assert.StartsWith("A customer requested you!", note.Body);
    }

    [Fact]
    public async Task A_preferred_rider_too_far_from_the_pickup_falls_back_to_the_nearest_rider()
    {
        var preferredFar = new RiderReference("RDR-PREF", "USR-PREF", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var nearest = new RiderReference("RDR-NEAR", "USR-NEAR", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var matcher = CreateMatcher(
            riders: [preferredFar, nearest],
            nearby: [new NearbyRider("RDR-NEAR", 6.5, 3.4, 0.5), new NearbyRider("RDR-PREF", 7.38, 3.95, 115)]);

        var chosen = await matcher.FindAsync(PlanLeg("RDR-PREF"), new HashSet<string>());

        Assert.Equal("RDR-NEAR", chosen?.RiderId);
    }

    [Fact]
    public async Task Offline_preferred_rider_falls_back_immediately_to_nearest_online_rider()
    {
        var preferredOffline = new RiderReference("RDR-PREF", "USR-PREF", true, false, "Motorcycle", new DateOnly(2030, 1, 1));
        var nearestOnline = new RiderReference("RDR-NEAR", "USR-NEAR", true, true, "Motorcycle", new DateOnly(2030, 1, 1));

        var matcher = CreateMatcher(
            riders: [preferredOffline, nearestOnline],
            nearby: [new NearbyRider("RDR-NEAR", 6.5, 3.4, 0.5)]);
        var leg = PlanLeg("RDR-PREF");

        var chosen = await matcher.FindAsync(leg, new HashSet<string>());

        Assert.NotNull(chosen);
        Assert.Equal("RDR-NEAR", chosen!.RiderId);
    }

    [Fact]
    public async Task Busy_preferred_rider_falls_back_immediately_to_nearest_online_rider()
    {
        var preferredBusy = new RiderReference("RDR-PREF", "USR-PREF", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var nearestFree = new RiderReference("RDR-NEAR", "USR-NEAR", true, true, "Motorcycle", new DateOnly(2030, 1, 1));

        var matcher = CreateMatcher(
            riders: [preferredBusy, nearestFree],
            nearby: [new NearbyRider("RDR-NEAR", 6.5, 3.4, 0.5)],
            busyRiderIds: ["RDR-PREF"]);
        var leg = PlanLeg("RDR-PREF");

        var chosen = await matcher.FindAsync(leg, new HashSet<string>());

        Assert.NotNull(chosen);
        Assert.Equal("RDR-NEAR", chosen!.RiderId);
    }

    [Fact]
    public async Task Declined_or_expired_preferred_rider_falls_back_to_nearest_online_rider()
    {
        var preferred = new RiderReference("RDR-PREF", "USR-PREF", true, true, "Motorcycle", new DateOnly(2030, 1, 1));
        var nearest = new RiderReference("RDR-NEAR", "USR-NEAR", true, true, "Motorcycle", new DateOnly(2030, 1, 1));

        var matcher = CreateMatcher(
            riders: [preferred, nearest],
            nearby: [new NearbyRider("RDR-NEAR", 6.5, 3.4, 0.5)]);

        // Declined offer path
        var declinedLeg = PlanLeg("RDR-PREF");
        var firstOffer = declinedLeg.Offer("RDR-PREF", "USR-PREF", Now);
        Assert.Null(declinedLeg.Decline(firstOffer.Id, "USR-PREF", Now.AddSeconds(5)));

        var afterDecline = await matcher.FindAsync(declinedLeg, declinedLeg.RidersNotToAsk(Now.AddSeconds(6)));
        Assert.Equal("RDR-NEAR", afterDecline?.RiderId);

        // Expired 30-second offer path
        var expiredLeg = PlanLeg("RDR-PREF");
        var timedOut = expiredLeg.Offer("RDR-PREF", "USR-PREF", Now);
        Assert.Equal(LegRefusal.NoLongerOpen, expiredLeg.Accept(timedOut.Id, "USR-PREF", Now.AddSeconds(31)));

        var afterExpiry = await matcher.FindAsync(expiredLeg, expiredLeg.RidersNotToAsk(Now.AddSeconds(31)));
        Assert.Equal("RDR-NEAR", afterExpiry?.RiderId);
    }

    [Fact]
    public async Task Available_riders_filters_ineligible_and_sorts_past_riders_then_online_first()
    {
        var directory = new StubRiderDirectory(
            verified:
            [
                new VerifiedRiderEntry("RDR-OFFLINE", "USR-OFFLINE", "Car", "Lagos", false, new DateOnly(2030, 1, 1)),
                new VerifiedRiderEntry("RDR-ONLINE", "USR-ONLINE", "Motorcycle", "Lagos", true, new DateOnly(2030, 1, 1)),
                new VerifiedRiderEntry("RDR-TRUSTED", "USR-TRUSTED", "Motorcycle", "Lagos", false, new DateOnly(2030, 1, 1)),
                new VerifiedRiderEntry("RDR-EXPIRED", "USR-EXPIRED", "Bicycle", "Lagos", true, new DateOnly(2026, 12, 1)),
                new VerifiedRiderEntry("RDR-BLACK", "USR-BLACK", "Motorcycle", "Lagos", true, new DateOnly(2030, 1, 1)),
                new VerifiedRiderEntry("RDR-NOGUAR", "USR-NOGUAR", "Motorcycle", "Lagos", true, new DateOnly(2030, 1, 1))
            ]);
        var users = new StubUserDirectory(
            [
                new UserContact("USR-OFFLINE", "off@example.com", "Bola Offline", "Rider", "+2348000000001"),
                new UserContact("USR-ONLINE", "on@example.com", "Chidi Online", "Rider", "+2348000000002"),
                new UserContact("USR-TRUSTED", "trust@example.com", "Tunde Trusted", "Rider", "+2348000000003"),
                new UserContact("USR-EXPIRED", "exp@example.com", "Expired Rider", "Rider", "+2348000000004"),
                new UserContact("USR-BLACK", "black@example.com", "Blocked Rider", "Rider", "+2348000000005"),
                new UserContact("USR-NOGUAR", "ng@example.com", "No Guarantor", "Rider", "+2348000000006")
            ]);
        var useCase = new ListAvailableRiders(
            directory,
            new StubDueDiligence(blockedUserIds: ["USR-NOGUAR"]),
            new StubBlacklist(blockedEmails: ["black@example.com"]),
            users,
            new StubOrderWorkflow(completedCounts: new Dictionary<string, int> { ["USR-TRUSTED"] = 3 }),
            new FixedTimeProvider(Now));

        var result = await useCase.HandleAsync("USR-CUST", "Lagos");

        Assert.Equal(["RDR-TRUSTED", "RDR-ONLINE", "RDR-OFFLINE"], result.Select(r => r.RiderId).ToArray());
        Assert.Equal(3, result[0].CompletedTripsWithYou);
        Assert.Equal("Tunde T.", result[0].DisplayName);
        Assert.True(result[1].IsOnline);
        Assert.False(result[2].IsOnline);
    }

    [Fact]
    public async Task Available_riders_needs_a_city_and_stops_at_the_limit()
    {
        var riders = Enumerable.Range(1, ListAvailableRiders.MaxRiders + 5).ToList();
        var useCase = new ListAvailableRiders(
            new StubRiderDirectory(verified: riders
                .Select(n => new VerifiedRiderEntry($"RDR-{n}", $"USR-{n}", "Car", "Lagos", true, new DateOnly(2030, 1, 1))).ToList()),
            new StubDueDiligence(),
            new StubBlacklist(),
            new StubUserDirectory(riders.Select(n => new UserContact($"USR-{n}", $"r{n}@example.com", $"Ade Rider{n}", "Rider", null)).ToList()),
            new StubOrderWorkflow(completedCounts: new Dictionary<string, int>()),
            new FixedTimeProvider(Now));

        Assert.Empty(await useCase.HandleAsync("USR-CUST", " "));
        var listed = await useCase.HandleAsync("USR-CUST", "Lagos");
        Assert.Equal(ListAvailableRiders.MaxRiders, listed.Count);
        Assert.All(listed, r => Assert.Equal("Ade R.", r.DisplayName));
    }

    private static RiderMatcher CreateMatcher(
        IReadOnlyList<RiderReference> riders,
        IReadOnlyList<NearbyRider> nearby,
        IReadOnlyCollection<string>? busyRiderIds = null,
        StubLegRepo? legs = null)
    {
        var contacts = riders.Select(r => new UserContact(r.UserId, $"{r.RiderId}@example.com", r.RiderId, "Rider", "+2348011111111")).ToList();
        return new RiderMatcher(
            new StubRiderLocations(nearby),
            new StubRiderDirectory(references: riders, positions: nearby),
            new StubDueDiligence(),
            new StubUserDirectory(contacts),
            new StubBlacklist(),
            legs ?? new StubLegRepo(busyRiderIds),
            new FixedTimeProvider(Now));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubRiderLocations(IReadOnlyList<NearbyRider> nearby) : IRiderLocations
    {
        public bool IsAvailable => true;
        public Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(string riderId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<GeoPoint?> FindAsync(string riderId, CancellationToken ct = default) => Task.FromResult<GeoPoint?>(null);
        public Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default) =>
            Task.FromResult(nearby);
    }

    private sealed class StubRiderDirectory(
        IReadOnlyList<RiderReference>? references = null,
        IReadOnlyList<VerifiedRiderEntry>? verified = null,
        IReadOnlyList<NearbyRider>? positions = null) : IRiderDirectory
    {
        private readonly IReadOnlyList<RiderReference> _refs = references ?? [];
        private readonly IReadOnlyList<VerifiedRiderEntry> _verified = verified ?? [];

        public Task<RiderReference?> FindByUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(_refs.FirstOrDefault(r => r.UserId == userId));
        public Task<RiderReference?> FindAsync(string riderId, CancellationToken ct = default) =>
            Task.FromResult(_refs.FirstOrDefault(r => r.RiderId == riderId));
        public Task<RiderPosition?> FindPositionAsync(string riderId, CancellationToken ct = default) =>
            Task.FromResult(positions?.FirstOrDefault(p => p.RiderId == riderId) is { } at
                ? new RiderPosition(riderId, at.Latitude, at.Longitude, Now)
                : null);
        public Task<IReadOnlyList<VerifiedRiderEntry>> ListVerifiedAsync(string? city = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<VerifiedRiderEntry>>(
                string.IsNullOrWhiteSpace(city)
                    ? _verified
                    : _verified.Where(v => string.Equals(v.City, city.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
    }

    private sealed class StubDueDiligence(IReadOnlyCollection<string>? blockedUserIds = null) : IDueDiligence
    {
        private readonly HashSet<string> _blocked = blockedUserIds is null ? [] : [.. blockedUserIds];
        public Task<string> GetLevelAsync(string userId, CancellationToken ct = default) => Task.FromResult("Verified");
        public Task<bool> CanRiderGoOnlineAsync(string riderUserId, CancellationToken ct = default) =>
            Task.FromResult(!_blocked.Contains(riderUserId));
    }

    private sealed class StubBlacklist(IReadOnlyCollection<string>? blockedEmails = null) : IBlacklist
    {
        private readonly HashSet<string> _blocked = blockedEmails is null ? [] : new HashSet<string>(blockedEmails, StringComparer.OrdinalIgnoreCase);
        public Task<bool> IsBlacklistedAsync(BlacklistCheck subject, CancellationToken ct = default) =>
            Task.FromResult(subject.Email is not null && _blocked.Contains(subject.Email));
    }

    private sealed class StubUserDirectory(IReadOnlyList<UserContact> contacts) : IUserDirectory
    {
        public Task<string?> GetEmailAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(contacts.FirstOrDefault(c => c.UserId == userId)?.Email);
        public Task<UserContact?> GetContactAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(contacts.FirstOrDefault(c => c.UserId == userId));
        public Task<string?> GetRoleAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(contacts.FirstOrDefault(c => c.UserId == userId)?.Role);
        public Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<UserRoleCounts> CountByRoleAsync(CancellationToken ct = default) =>
            Task.FromResult(new UserRoleCounts(0, 0, contacts.Count, 0));
        public Task<IReadOnlyList<UserContact>> GetContactsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UserContact>>(contacts.Where(c => userIds.Contains(c.UserId)).ToList());
        public Task<IReadOnlyList<string>> SearchUserIdsAsync(string term, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class StubLegRepo(IReadOnlyCollection<string>? busyRiderIds = null) : IDeliveryLegRepository
    {
        private readonly HashSet<string> _busy = busyRiderIds is null ? [] : [.. busyRiderIds];

        public Task<DeliveryLeg?> FindAsync(string legId, CancellationToken ct = default) => Task.FromResult<DeliveryLeg?>(null);
        public Task<DeliveryLeg?> FindByOfferAsync(string offerId, CancellationToken ct = default) => Task.FromResult<DeliveryLeg?>(null);
        public Task<IReadOnlyList<DeliveryLeg>> ListForOrderAsync(string orderId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<IReadOnlyList<string>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlySet<string>> BusyRiderIdsAsync(IReadOnlyCollection<string> riderIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(riderIds.Where(_busy.Contains).ToHashSet());
        public Task<IReadOnlyList<DeliveryLeg>> ListOfferedToAsync(string riderUserId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> ListForRiderAsync(string riderUserId, IReadOnlyCollection<LegStatus> statuses, PageRequest page, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<DeliveryLeg>, int)>(([], 0));
        public Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> SearchAsync(LegStatus? status, string? orderId, PageRequest page, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<DeliveryLeg>, int)>(([], 0));
        public Task<IReadOnlyList<DeliveryLeg>> ListCompletedSinceAsync(DateTimeOffset since, int limit, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<IReadOnlyList<DeliveryLeg>> ListActiveForRiderAsync(string riderUserId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<IReadOnlyList<DeliveryLeg>> ListOrderMovesDueAsync(int limit, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<IReadOnlyList<string>> ListOpenOrderIdsAsync(int limit, int skip = 0, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<DeliveryLeg>> ListGoodsHeldByAsync(string riderUserId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DeliveryLeg>>([]);
        public Task<IReadOnlyList<string>> ListStalledAsync(DateTimeOffset assignedBefore, DateTimeOffset collectedBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public void Add(DeliveryLeg leg) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class RecordingNotifications : INotificationPublisher
    {
        public List<(string UserId, string Title, string Body)> Sent { get; } = [];
        public Task NotifyRoleAsync(string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default)
        {
            Sent.Add((userId, title, body));
            return Task.CompletedTask;
        }
        public Task NotifyUserAsync(string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default)
        {
            Sent.Add((userId, title, body));
            return Task.CompletedTask;
        }
    }

    private sealed class StubOrderWorkflow(IReadOnlyDictionary<string, int> completedCounts) : IOrderWorkflow
    {
        public Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(string orderId, string toStatus, string? reason = null, CancellationToken ct = default) =>
            throw new NotImplementedException();
        public Task<Result<OrderTimelineResponse>> ApplyRiderHandoverAsync(string orderId, string toStatus, string riderUserId, CancellationToken ct = default) =>
            throw new NotImplementedException();
        public Task<OrderPaymentInfo?> FindForPaymentAsync(string orderId, CancellationToken ct = default) => Task.FromResult<OrderPaymentInfo?>(null);
        public Task<IReadOnlyList<OrderPaymentInfo>> FindManyForPaymentAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrderPaymentInfo>>([]);
        public Task<IReadOnlyList<string>> ListDeliveredBeforeAsync(DateTimeOffset deliveredBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default) => Task.FromResult(Result<bool>.Success(true));
        public Task<Result<bool>> RemoveRiderAsync(string orderId, string riderUserId, CancellationToken ct = default) => Task.FromResult(Result<bool>.Success(true));
        public Task<OrderDispatchInfo?> FindForDispatchAsync(string orderId, CancellationToken ct = default) => Task.FromResult<OrderDispatchInfo?>(null);
        public Task<OrderStopAddresses?> FindStopAddressesAsync(string orderId, CancellationToken ct = default) => Task.FromResult<OrderStopAddresses?>(null);
        public Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(string customerUserId, CancellationToken ct = default) =>
            Task.FromResult(completedCounts);

        public Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }
}
