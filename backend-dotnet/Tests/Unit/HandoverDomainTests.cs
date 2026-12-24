using TailorFit.BuildingBlocks.Domain;
using TailorFit.Modules.Dispatch.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Handover proof on a trip (T21): order of handovers, codes, the wrong-code lock and who may see what.</summary>
public class HandoverDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    private static DeliveryLeg AssignedLeg(LegKind kind = LegKind.MaterialPickup)
    {
        var leg = DeliveryLeg.Plan(new LegPlan("ORD-1", kind, 6.5, 3.4, "Lekki", 6.45, 3.39, "Yaba", 12_000, 2_300_00, 9_000, "NGN"), Now);
        var offer = leg.Offer("RDR-1", "USR-1", Now);
        Assert.Null(leg.Accept(offer.Id, "USR-1", Now));
        return leg;
    }

    private static string Photo(DeliveryLeg leg, HandoverStage stage) => leg.PhotoFolder(stage) + "p.jpg";

    private static string Other(string code) => ((int.Parse(code) + 1) % 10_000).ToString("D4");

    [Fact]
    public void Codes_are_four_digits_and_different_for_pickup_and_drop_off()
    {
        for (var i = 0; i < 200; i++)
        {
            var leg = AssignedLeg();
            Assert.Matches("^[0-9]{4}$", leg.PickupCode);
            Assert.Matches("^[0-9]{4}$", leg.DropoffCode);
            Assert.NotEqual(leg.PickupCode, leg.DropoffCode);
        }
    }

    [Fact]
    public void Pickup_comes_first_then_drop_off_and_each_only_once()
    {
        var leg = AssignedLeg();
        Assert.Equal(HandoverResult.OutOfOrder,
            leg.RecordHandover(HandoverStage.Dropoff, "USR-1", leg.DropoffCode, Photo(leg, HandoverStage.Dropoff), null, null, Now).Result);
        Assert.Equal(HandoverResult.NotYourTrip,
            leg.RecordHandover(HandoverStage.Pickup, "USR-2", leg.PickupCode, Photo(leg, HandoverStage.Pickup), null, null, Now).Result);

        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", $" {leg.PickupCode} ", Photo(leg, HandoverStage.Pickup), 6.5, 3.4, Now).Result);
        Assert.Equal((HandoverStage?)HandoverStage.Dropoff, leg.NextHandover);
        Assert.Equal(HandoverResult.OutOfOrder,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, Photo(leg, HandoverStage.Pickup), null, null, Now).Result);

        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Dropoff, "USR-1", leg.DropoffCode, Photo(leg, HandoverStage.Dropoff), null, null, Now).Result);
        Assert.Null(leg.NextHandover);
        Assert.Equal([HandoverStage.Pickup, HandoverStage.Dropoff], leg.Handovers.Select(h => h.Stage));
    }

    [Fact]
    public void A_photo_from_another_folder_is_a_bug_not_a_handover()
    {
        var leg = AssignedLeg();
        Assert.Throws<ArgumentException>(() =>
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, "handovers/LEG-OTHER/pickup/p.jpg", null, null, Now));
    }

    [Fact]
    public void The_fifth_wrong_code_replaces_the_code_and_pauses_handovers()
    {
        var leg = AssignedLeg();
        var original = leg.PickupCode;
        var photo = Photo(leg, HandoverStage.Pickup);

        for (var left = DeliveryLeg.MaxHandoverAttempts - 1; left > 0; left--)
            Assert.Equal(new HandoverOutcome(HandoverResult.WrongCode, left),
                leg.RecordHandover(HandoverStage.Pickup, "USR-1", Other(original), photo, null, null, Now));

        var locked = leg.RecordHandover(HandoverStage.Pickup, "USR-1", Other(original), photo, null, null, Now);
        Assert.Equal((HandoverResult.Locked, true, Now + DeliveryLeg.HandoverLockout), (locked.Result, locked.CodeReplaced, locked.LockedUntilUtc));
        Assert.NotEqual(original, leg.PickupCode);
        Assert.NotEqual(leg.DropoffCode, leg.PickupCode);

        Assert.Equal(HandoverResult.Locked,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, photo, null, null, Now.AddMinutes(14)).Result);
        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, photo, null, null, Now.AddMinutes(16)).Result);
    }

    [Fact]
    public void The_fabric_run_goes_customer_to_tailor_and_the_garment_run_back()
    {
        var fabric = AssignedLeg(LegKind.MaterialPickup);
        Assert.Equal(fabric.PickupCode, fabric.CodeFor(HandoverParty.Customer));
        Assert.Equal(fabric.DropoffCode, fabric.CodeFor(HandoverParty.Tailor));

        var garment = AssignedLeg(LegKind.Delivery);
        Assert.Equal(garment.PickupCode, garment.CodeFor(HandoverParty.Tailor));
        Assert.Equal(garment.DropoffCode, garment.CodeFor(HandoverParty.Customer));

        garment.Cancel(Now);
        Assert.Null(garment.CodeFor(HandoverParty.Customer));
    }

    [Fact]
    public void Tailors_see_the_rider_only_while_a_garment_is_collected_from_them()
    {
        var fabric = AssignedLeg(LegKind.MaterialPickup);
        Assert.True(fabric.MaySeeRiderPosition(HandoverParty.Customer));
        Assert.False(fabric.MaySeeRiderPosition(HandoverParty.Tailor));
        Assert.False(fabric.MaySeeArrivalTime(HandoverParty.Tailor));
        fabric.RecordHandover(HandoverStage.Pickup, "USR-1", fabric.PickupCode, Photo(fabric, HandoverStage.Pickup), null, null, Now);
        Assert.False(fabric.MaySeeRiderPosition(HandoverParty.Tailor));
        Assert.True(fabric.MaySeeArrivalTime(HandoverParty.Tailor));
        Assert.Equal((6.45, 3.39), fabric.NextStop);

        var garment = AssignedLeg(LegKind.Delivery);
        Assert.True(garment.MaySeeRiderPosition(HandoverParty.Tailor));
        garment.RecordHandover(HandoverStage.Pickup, "USR-1", garment.PickupCode, Photo(garment, HandoverStage.Pickup), null, null, Now);
        Assert.False(garment.MaySeeRiderPosition(HandoverParty.Tailor));
        Assert.False(garment.MaySeeArrivalTime(HandoverParty.Tailor));
        Assert.True(garment.MaySeeRiderPosition(HandoverParty.Customer));
    }

    [Fact]
    public void Without_a_required_pin_nothing_is_needed_and_photos_are_always_optional()
    {
        var leg = AssignedLeg();
        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", null, null, null, null, Now, codeRequired: false).Result);
        Assert.Equal(0, leg.PickupCodeFailures);
        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Dropoff, "USR-1", leg.DropoffCode, null, null, null, Now).Result);
        Assert.All(leg.Handovers, h => Assert.Null(h.PhotoObjectKey));
    }

    [Fact]
    public void A_customer_setting_starts_on_and_reports_real_changes_only()
    {
        var settings = CustomerHandoverSettings.Create("CUS-1", Now);
        Assert.True(settings.RequirePin);
        Assert.False(settings.Set(true, Now));
        Assert.True(settings.Set(false, Now.AddMinutes(1)));
        Assert.Equal((false, Now.AddMinutes(1)), (settings.RequirePin, settings.UpdatedAtUtc));
    }

    [Fact]
    public void Codes_compare_whole_four_digit_strings_only()
    {
        Assert.True(HandoverCode.Matches("0042", "0042"));
        Assert.False(HandoverCode.Matches("0042", "42"));
        Assert.False(HandoverCode.Matches("0042", "00420"));
        Assert.False(HandoverCode.Matches("0042", null));
    }

    [Fact]
    public void Returning_to_tailor_rotates_dropoff_code_and_clears_customer_door_lockout()
    {
        var leg = AssignedLeg(LegKind.Delivery);
        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, Photo(leg, HandoverStage.Pickup), null, null, Now).Result);

        // Customer has the drop-off code; trigger wrong-code lockout at the customer's door.
        var dropoffPhoto = Photo(leg, HandoverStage.Dropoff);
        for (var i = 0; i < DeliveryLeg.MaxHandoverAttempts; i++)
            leg.RecordHandover(HandoverStage.Dropoff, "USR-1", Other(leg.DropoffCode), dropoffPhoto, null, null, Now);
        Assert.NotNull(leg.HandoverLockedUntilUtc);

        // One more failure counter check: capture the code the customer could read right before the rider marks them unavailable.
        var codeVisibleToCustomer = leg.DropoffCode;
        Assert.Equal(codeVisibleToCustomer, leg.CodeFor(HandoverParty.Customer));

        Assert.True(leg.CustomerUnavailable(Now));
        Assert.True(leg.ReturningToTailor);
        Assert.NotEqual(codeVisibleToCustomer, leg.DropoffCode);
        Assert.NotEqual(leg.PickupCode, leg.DropoffCode);
        Assert.Null(leg.CodeFor(HandoverParty.Customer));
        Assert.Equal(leg.DropoffCode, leg.CodeFor(HandoverParty.Tailor));
        Assert.Equal(0, leg.DropoffCodeFailures);
        Assert.Null(leg.HandoverLockedUntilUtc);

        // The tailor can immediately confirm the return drop-off with the fresh code without waiting out the customer lockout.
        Assert.Equal(HandoverResult.Verified,
            leg.RecordHandover(HandoverStage.Dropoff, "USR-1", leg.DropoffCode, dropoffPhoto, null, null, Now).Result);
    }

    private static DeliveryLeg CollectedLeg()
    {
        var leg = AssignedLeg();
        Assert.Equal(HandoverResult.Verified, leg.RecordHandover(HandoverStage.Pickup, "USR-1", leg.PickupCode, null, null, null, Now).Result);
        return leg;
    }

    [Fact]
    public void Goods_stay_with_the_first_rider_until_the_next_one_enters_their_code()
    {
        var leg = CollectedLeg();
        Assert.Equal("USR-1", leg.Reassign("RDR-2", "USR-2", Now));

        Assert.Equal(("USR-1", (HandoverStage?)HandoverStage.Transfer), (leg.GoodsWithRiderUserId, leg.NextHandover));
        Assert.Equal(HandoverResult.OutOfOrder, leg.RecordHandover(HandoverStage.Dropoff, "USR-2", leg.DropoffCode, null, null, null, Now).Result);
        Assert.Equal(HandoverResult.WrongCode,
            leg.RecordHandover(HandoverStage.Transfer, "USR-2", Other(leg.TransferCode!), null, null, null, Now).Result);
        Assert.Equal(HandoverResult.Verified, leg.RecordHandover(HandoverStage.Transfer, "USR-2", leg.TransferCode, null, null, null, Now).Result);

        var passed = leg.Handovers.Single(h => h.Stage == HandoverStage.Transfer);
        Assert.Equal(("USR-1", "USR-2"), (passed.FromRiderUserId, passed.RiderUserId));
        Assert.Null(leg.GoodsWithRiderUserId);
        Assert.Null(leg.TransferCode);
        Assert.Equal((HandoverStage?)HandoverStage.Dropoff, leg.NextHandover);
    }

    [Fact]
    public void A_second_change_of_rider_still_takes_the_goods_from_whoever_has_them()
    {
        var leg = CollectedLeg();
        leg.Reassign("RDR-2", "USR-2", Now);
        leg.Reassign("RDR-3", "USR-3", Now);
        Assert.Equal("USR-1", leg.GoodsWithRiderUserId);

        // Giving the trip back to the rider who has the goods needs no code.
        leg.Reassign("RDR-1", "USR-1", Now);
        Assert.Null(leg.GoodsWithRiderUserId);
        Assert.Equal((HandoverStage?)HandoverStage.Dropoff, leg.NextHandover);
    }

    [Fact]
    public void An_admin_can_say_the_goods_were_already_passed_and_it_is_still_recorded()
    {
        var leg = CollectedLeg();
        Assert.Throws<ArgumentException>(() => leg.Reassign(null, null, Now, goodsAlreadyPassed: true));
        leg.Reassign("RDR-2", "USR-2", Now, goodsAlreadyPassed: true);
        Assert.Equal((HandoverStage?)HandoverStage.Dropoff, leg.NextHandover);
        Assert.Equal("USR-1", leg.Handovers.Single(h => h.Stage == HandoverStage.Transfer).FromRiderUserId);
    }

    [Fact]
    public void A_change_of_rider_before_the_pickup_needs_no_transfer()
    {
        var leg = AssignedLeg();
        leg.Reassign("RDR-2", "USR-2", Now);
        Assert.Equal((HandoverStage?)HandoverStage.Pickup, leg.NextHandover);
        Assert.Null(leg.TransferCode);
    }

    [Fact]
    public void A_rider_who_takes_too_long_is_reported_once()
    {
        var leg = AssignedLeg();
        Assert.False(leg.RaiseStalled(Now + DeliveryLeg.CollectWithin - TimeSpan.FromMinutes(1)));
        Assert.True(leg.RaiseStalled(Now + DeliveryLeg.CollectWithin));
        Assert.False(leg.RaiseStalled(Now + DeliveryLeg.CollectWithin));

        var carrying = CollectedLeg();
        Assert.False(carrying.RaiseStalled(Now + DeliveryLeg.CollectWithin));
        Assert.True(carrying.RaiseStalled(Now + DeliveryLeg.DeliverWithin));
    }
}
