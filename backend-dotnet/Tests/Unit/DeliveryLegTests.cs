using TailorFit.Modules.Dispatch.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class DeliveryLegTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    private static DeliveryLeg NewLeg(long fee = 5_000_00, int shareBps = 9_000) => DeliveryLeg.Plan(
        new LegPlan("ORD-1", LegKind.MaterialPickup, 6.5, 3.4, "Lekki", 6.45, 3.39, "Tailor", 12_000, fee, shareBps, "NGN"), Now);

    [Fact]
    public void The_rider_gets_90_percent_of_the_trip_fee_locked_when_they_accept()
    {
        var leg = NewLeg();
        var offer = leg.Offer("RDR-1", "USR-1", Now);
        Assert.Equal(Now + DeliveryLeg.OfferWindow, offer.ExpiresAtUtc);
        Assert.Null(leg.RiderPayMinor);

        Assert.Null(leg.Accept(offer.Id, "USR-1", Now.AddSeconds(10)));
        Assert.Equal((LegStatus.Assigned, 4_500_00L), (leg.Status, leg.RiderPayMinor));

        leg.Complete(Now.AddHours(1));
        Assert.Equal(LegStatus.Completed, leg.Status);
    }

    [Theory]
    [InlineData(1_115, 9_000, 1_004)]   // 1,003.5 rounds half away from zero
    [InlineData(0, 9_000, 0)]
    [InlineData(2_300_00, 10_000, 2_300_00)]
    public void Pay_rounds_half_away_from_zero(long fee, int bps, long pay) =>
        Assert.Equal(pay, NewLeg(fee, bps).ExpectedRiderPayMinor);

    [Fact]
    public void A_late_answer_is_refused_and_the_trip_searches_again()
    {
        var leg = NewLeg();
        var offer = leg.Offer("RDR-1", "USR-1", Now);

        Assert.Equal(LegRefusal.NoLongerOpen, leg.Accept(offer.Id, "USR-1", Now.AddSeconds(31)));
        Assert.Equal((LegStatus.Searching, OfferStatus.Expired), (leg.Status, offer.Status));
        Assert.Contains("RDR-1", leg.RidersNotToAsk(Now.AddSeconds(31)));
        Assert.DoesNotContain("RDR-1", leg.RidersNotToAsk(Now.AddSeconds(31) + DeliveryLeg.AskAgainAfter + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void Only_the_rider_offered_can_answer_and_only_once()
    {
        var leg = NewLeg();
        var offer = leg.Offer("RDR-1", "USR-1", Now);

        Assert.Equal(LegRefusal.NotFound, leg.Accept(offer.Id, "USR-2", Now));
        Assert.Null(leg.Decline(offer.Id, "USR-1", Now));
        Assert.Equal(LegRefusal.NoLongerOpen, leg.Accept(offer.Id, "USR-1", Now));
        Assert.True(leg.IsDueForSearch(Now));
    }

    [Fact]
    public void An_empty_search_waits_30_seconds_and_raises_the_alarm_only_once()
    {
        var leg = NewLeg();
        Assert.True(leg.NoRiderFound(Now));
        Assert.False(leg.IsDueForSearch(Now.AddSeconds(29)));
        Assert.True(leg.IsDueForSearch(Now.AddSeconds(30)));
        Assert.False(leg.NoRiderFound(Now.AddSeconds(30)));
    }

    [Fact]
    public void Reassigning_withdraws_the_rider_and_never_offers_them_the_trip_again()
    {
        var leg = NewLeg();
        leg.Accept(leg.Offer("RDR-1", "USR-1", Now).Id, "USR-1", Now);

        Assert.Equal("USR-1", leg.Reassign("RDR-2", "USR-2", Now.AddMinutes(1)));
        Assert.Equal(("RDR-2", LegStatus.Assigned, 4_500_00L), (leg.RiderId, leg.Status, leg.RiderPayMinor));
        Assert.Equal("USR-2", leg.Reassign(null, null, Now.AddHours(2)));
        Assert.Equal(LegStatus.Searching, leg.Status);
        Assert.Contains("RDR-1", leg.RidersNotToAsk(Now.AddHours(2)));
    }

    [Fact]
    public void Cancelling_withdraws_a_live_offer_and_closed_trips_cant_change()
    {
        var leg = NewLeg();
        var offer = leg.Offer("RDR-1", "USR-1", Now);
        leg.Cancel(Now);

        Assert.Equal((LegStatus.Cancelled, OfferStatus.Withdrawn), (leg.Status, offer.Status));
        Assert.Throws<InvalidOperationException>(() => leg.Reassign(null, null, Now));
        Assert.Throws<InvalidOperationException>(() => leg.Complete(Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => NewLeg(-1));
    }
}
