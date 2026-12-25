using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T31: Custom design requests, tailor quoting rules, and awarding into an auto-accepted order.</summary>
public class CustomRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static CustomRequest DraftRequest(bool hasMaterial = false)
    {
        var (req, problem) = CustomRequest.Create(
            "CUS-1",
            "Emerald silk wedding gown",
            "Floor-length emerald gown with pleated waist and detachable cape.",
            "Gown",
            hasMaterial,
            DateOnly.FromDateTime(Now.UtcDateTime).AddDays(21),
            6.45,
            3.39,
            "Lagos",
            "ng",
            Now);
        Assert.Null(problem);
        Assert.NotNull(req);
        return req!;
    }

    private static CustomRequest OpenRequestWithMatches(bool hasMaterial = false)
    {
        var req = DraftRequest(hasMaterial);
        var (photo, pErr) = req.AddPhoto("image/jpeg", Now);
        Assert.Null(pErr);
        Assert.NotNull(photo);
        var matches = new[]
        {
            CustomRequestMatch.Create(req.Id, "TLR-1", "USR-T1", "House of Aso", "Lagos", 4.8, 12, 30, 2.1, 88.0),
            CustomRequestMatch.Create(req.Id, "TLR-2", "USR-T2", "Zaria Couture", "Lagos", 4.5, 6, 14, 4.3, 74.0),
        };
        Assert.Null(req.Publish(matches, Now));
        return req;
    }

    [Fact]
    public void Create_validates_inputs_and_normalises_country_and_category()
    {
        var (badTitle, err1) = CustomRequest.Create("CUS-1", "Hi", "Long enough description here.", null, true, null, 6.4, 3.3, "Lagos", "NG", Now);
        Assert.Null(badTitle);
        Assert.Contains("title", err1!);

        var (badDesc, err2) = CustomRequest.Create("CUS-1", "Valid Title", "Short", null, true, null, 6.4, 3.3, "Lagos", "NG", Now);
        Assert.Null(badDesc);
        Assert.Contains("description", err2!);

        var (badCat, err3) = CustomRequest.Create("CUS-1", "Valid Title", "Long enough description here.", "Spacesuit", true, null, 6.4, 3.3, "Lagos", "NG", Now);
        Assert.Null(badCat);
        Assert.Contains("category", err3!);

        var (pastDate, err4) = CustomRequest.Create("CUS-1", "Valid Title", "Long enough description here.", "Gown", true, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(-1), 6.4, 3.3, "Lagos", "NG", Now);
        Assert.Null(pastDate);
        Assert.Contains("neededBy", err4!);

        var valid = DraftRequest(hasMaterial: true);
        Assert.Equal("NG", valid.CountryCode);
        Assert.Equal("Gown", valid.Category);
        Assert.True(valid.HasMaterial);
        Assert.Equal(CustomRequestStatus.Draft, valid.Status);
    }

    [Fact]
    public void Publishing_requires_at_least_one_photo_and_enforces_photo_limit()
    {
        var req = DraftRequest();
        var matches = new[] { CustomRequestMatch.Create(req.Id, "TLR-1", "USR-T1", "House of Aso", "Lagos", 4.8, 12, 30, 2.1, 88.0) };
        Assert.NotNull(req.Publish(matches, Now));

        for (var i = 0; i < CustomRequest.MaxPhotos; i++)
        {
            var (photo, err) = req.AddPhoto("image/png", Now);
            Assert.Null(err);
            Assert.NotNull(photo);
        }

        var (fifth, limitErr) = req.AddPhoto("image/png", Now);
        Assert.Null(fifth);
        Assert.Contains("at most", limitErr!);

        var (badType, typeErr) = DraftRequest().AddPhoto("application/pdf", Now);
        Assert.Null(badType);
        Assert.Contains("contentType", typeErr!);

        Assert.Null(req.Publish(matches, Now));
        Assert.Equal(CustomRequestStatus.Open, req.Status);
        Assert.Equal(Now + CustomRequest.DefaultExpiry, req.ExpiresAtUtc);
    }

    [Fact]
    public void Matched_tailors_can_quote_update_and_withdraw_while_unmatched_tailors_cannot()
    {
        var req = OpenRequestWithMatches();

        var (unmatched, _, unmatchedErr, unmatchedConflict) = req.UpsertQuote("TLR-99", "USR-T99", "I can make this well", 7, 45_000_00, Now);
        Assert.Null(unmatched);
        Assert.False(unmatchedConflict);
        Assert.Contains("not matched", unmatchedErr!);

        var (q1, created, err1, _) = req.UpsertQuote("TLR-1", "USR-T1", "Includes emerald silk and hand beading.", 10, 85_000_00, Now);
        Assert.Null(err1);
        Assert.True(created);
        Assert.Equal(85_000_00, q1!.PriceMinor);
        Assert.Equal(10, q1.TurnaroundDays);

        var (q1Updated, createdAgain, err2, _) = req.UpsertQuote("TLR-1", "USR-T1", "Updated: ready in 8 days with lining.", 8, 80_000_00, Now.AddHours(1));
        Assert.Null(err2);
        Assert.False(createdAgain);
        Assert.Equal(q1.Id, q1Updated!.Id);
        Assert.Equal(80_000_00, q1Updated.PriceMinor);
        Assert.Equal(8, q1Updated.TurnaroundDays);

        var (withdrawn, wErr, _) = req.WithdrawQuote("TLR-1", Now.AddHours(2));
        Assert.True(withdrawn);
        Assert.Null(wErr);
        Assert.Equal(CustomQuoteStatus.Withdrawn, q1.Status);

        // Expired request stops accepting quotes.
        var (afterExpiry, _, expErr, expConflict) = req.UpsertQuote("TLR-2", "USR-T2", "Late quote attempt", 5, 50_000_00, Now + CustomRequest.DefaultExpiry + TimeSpan.FromMinutes(1));
        Assert.Null(afterExpiry);
        Assert.True(expConflict);
        Assert.Contains("no longer accepting", expErr!);
    }

    [Fact]
    public void Awarding_a_quote_selects_winner_declines_others_and_order_without_material_skips_fabric_pickup()
    {
        var req = OpenRequestWithMatches(hasMaterial: false);
        var (q1, _, _, _) = req.UpsertQuote("TLR-1", "USR-T1", "Italian emerald silk included.", 7, 65_000_00, Now);
        var (q2, _, _, _) = req.UpsertQuote("TLR-2", "USR-T2", "Custom drape and satin lining.", 9, 70_000_00, Now);

        var delivery = new OrderAddress("12 Admiralty Way", "Lagos", "Lagos", "NG", null, "+2348012345678", null, 6.44, 3.47);
        var pricing = new OrderPricing(1000, 9000, 1500_00, 1000, 9000, "R1", "R2", "R3", Now, 500, "R4");
        var charges = new OrderCharges(65_000_00, 0, 1, 2_000_00, 0, 3_250_00, 0, 70_250_00, 0, null, null, "NG", 0, 0);
        var deliverySnap = new OrderDelivery(
            DeliveryMethod.Delivery, false, 6.45, 3.39, "TRF-1", null,
            5000, 900, 1000_00, 1000_00, 0, 0, 0,
            HasMaterialPickupTrip: false, 0, 0, 0, 0, 0, 0, 0, 2_000_00, null, null);

        var order = Order.Place(new OrderPlacement(
            "CUS-1", "TLR-1", "USR-T1", null, req.Title, q1!.PriceMinor,
            "SET-1", "VER-1", delivery, MaterialPickupAddress: null, "Make waist snug",
            pricing, charges, deliverySnap, req.Id, q1.Id), Now);

        Assert.False(order.RequiresMaterialPickup);
        Assert.Equal(req.Id, order.CustomRequestId);
        Assert.Equal(q1.Id, order.CustomQuoteId);
        Assert.Null(order.Apply(OrderStatus.Accepted, OrderActor.Tailor, "USR-T1", "Quoted and accepted via custom design request.", Now));
        Assert.Equal(OrderStatus.Accepted, order.Status);

        Assert.Null(req.AwardQuote(q1.Id, order.Id, Now));
        Assert.Equal(CustomRequestStatus.Awarded, req.Status);
        Assert.Equal(q1.Id, req.SelectedQuoteId);
        Assert.Equal(order.Id, req.OrderId);
        Assert.Equal(CustomQuoteStatus.Selected, q1.Status);
        Assert.Equal(CustomQuoteStatus.Declined, q2!.Status);

        // Once paid, the tailor goes straight to TimelineIssued because no material pickup is needed.
        Assert.Null(order.Apply(OrderStatus.Paid, OrderActor.System, null, "Paystack verified", Now));
        var nextForTailor = OrderTransitions.NextFor(order, OrderActor.Tailor);
        Assert.Contains(OrderStatus.TimelineIssued, nextForTailor);
        Assert.DoesNotContain(OrderStatus.MaterialPickup, nextForTailor);
    }

    [Fact]
    public void Publishing_without_a_matched_tailor_keeps_the_draft()
    {
        var req = DraftRequest();
        req.AddPhoto("image/jpeg", Now);

        Assert.NotNull(req.Publish([], Now));
        Assert.Equal(CustomRequestStatus.Draft, req.Status);
    }

    [Theory]
    [InlineData(false, CustomQuoteStatus.Submitted)]
    [InlineData(true, CustomQuoteStatus.Withdrawn)]
    public void A_cancelled_order_brings_the_other_quotes_back(bool cancelledByTailor, CustomQuoteStatus pickedQuote)
    {
        var req = OpenRequestWithMatches();
        var picked = req.UpsertQuote("TLR-1", "USR-T1", "Silk included", 10, 90_000_00, Now).Quote!;
        var other = req.UpsertQuote("TLR-2", "USR-T2", "Satin included", 8, 80_000_00, Now).Quote!;
        Assert.Null(req.AwardQuote(picked.Id, "ORD-1", Now));

        var later = Now + CustomRequest.DefaultExpiry + TimeSpan.FromDays(1);
        Assert.False(req.ReopenAfterCancelledOrder("ORD-OTHER", cancelledByTailor, later));
        Assert.True(req.ReopenAfterCancelledOrder("ORD-1", cancelledByTailor, later));

        Assert.True(req.IsEffectivelyOpen(later));
        Assert.Equal(later + CustomRequest.ReopenedExpiry, req.ExpiresAtUtc);
        Assert.Null(req.OrderId);
        Assert.Null(req.SelectedQuoteId);
        Assert.Equal(CustomQuoteStatus.Submitted, other.Status);
        Assert.Equal(pickedQuote, picked.Status);
        Assert.Null(req.AwardQuote(other.Id, "ORD-2", later));
    }
}
