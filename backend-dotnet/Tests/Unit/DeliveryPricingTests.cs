using System.Reflection;
using TailorFit.BuildingBlocks.Infrastructure.Maps;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Pricing.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Distance-based delivery fees (T20a): the formula, which tariff applies, the rider's share and self-pickup.</summary>
public class DeliveryPricingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);

    private static DeliveryTariff Tariff(
        string? country = null, string? city = null, long baseFee = 500_00, long perKm = 150_00, long handling = 0, long express = 300_00,
        int? longFromKm = null, long longFee = 0, long extras = 2_000_00, DateTimeOffset? from = null, string currency = "NGN") =>
        DeliveryTariff.Create(
            new DeliveryTariffDraft(country, city, currency, baseFee, perKm, handling, express, longFromKm, longFee, extras,
                from ?? DateTimeOffset.UnixEpoch, "test"),
            "admin", Now);

    [Fact]
    public void The_customer_fee_is_base_plus_road_km_times_rate_plus_surcharges()
    {
        // Precious's example: ₦500 + 12 km × ₦150 + ₦300 express = ₦2,600.
        var fee = DeliveryPricing.CustomerFee(Tariff(), 12_000, express: true);
        Assert.Equal(2_600_00, fee.TotalMinor);
        Assert.Equal((500_00L, 1_800_00L, 0L, 300_00L, 0L), (fee.BaseMinor, fee.DistanceFeeMinor, fee.HandlingMinor, fee.ExpressMinor, fee.LongDistanceMinor));

        Assert.Equal(2_300_00, DeliveryPricing.CustomerFee(Tariff(), 12_000, express: false).TotalMinor);
        Assert.Equal(500_00 + 1_850_25 + 100_00, DeliveryPricing.CustomerFee(Tariff(handling: 100_00), 12_335, false).TotalMinor);   // 12.335 km × ₦150
    }

    [Fact]
    public void Long_trips_add_the_long_distance_surcharge_past_the_threshold()
    {
        var tariff = Tariff(longFromKm: 25, longFee: 1_000_00);
        Assert.Equal(0, DeliveryPricing.CustomerFee(tariff, 25_000, false).LongDistanceMinor);
        Assert.Equal(1_000_00, DeliveryPricing.CustomerFee(tariff, 25_001, false).LongDistanceMinor);
    }

    [Fact]
    public void The_rider_gets_their_share_of_each_trip_fee()
    {
        Assert.Equal(4_500_00, DeliveryPricing.RiderShare(5_000_00, 9_000));   // 90% of ₦5,000
        Assert.Equal(2_070_00, DeliveryPricing.RiderShare(2_300_00, 9_000));
    }

    [Fact]
    public void A_city_tariff_beats_its_country_which_beats_the_global_one()
    {
        var global = Tariff();
        var nigeria = Tariff("NG", baseFee: 600_00);
        var lagos = Tariff("NG", "Lagos", baseFee: 700_00);
        var future = Tariff("NG", "Lagos", baseFee: 900_00, from: Now.AddDays(1));
        var dollars = Tariff("NG", "Abuja", currency: "USD");
        var all = new[] { global, nigeria, lagos, future, dollars };

        Assert.Same(lagos, DeliveryTariff.Resolve(all, "ng", " lagos ", "NGN", Now));
        Assert.Same(future, DeliveryTariff.Resolve(all, "NG", "Lagos", "NGN", Now.AddDays(2)));
        Assert.Same(nigeria, DeliveryTariff.Resolve(all, "NG", "Abuja", "NGN", Now));
        Assert.Same(global, DeliveryTariff.Resolve(all, "GH", "Accra", "NGN", Now));
        Assert.Null(DeliveryTariff.Resolve([nigeria, lagos], "GH", "Accra", "NGN", Now));
    }

    [Theory]
    [InlineData("Nigeria", null, "NGN", 500_00L, 0L, null)]
    [InlineData(null, "Lagos", "NGN", 500_00L, 0L, null)]
    [InlineData("NG", null, "Naira", 500_00L, 0L, null)]
    [InlineData("NG", null, "NGN", -1L, 0L, null)]
    [InlineData("NG", null, "NGN", 0L, 0L, null)]
    [InlineData("NG", null, "NGN", 500_00L, 0L, 0)]
    public void Bad_tariffs_are_refused(string? country, string? city, string currency, long baseFee, long perKm, int? longFromKm)
    {
        var draft = new DeliveryTariffDraft(country, city, currency, baseFee, perKm, 0, 0, longFromKm, 0, 0, Now, "reason");
        Assert.NotNull(draft.Validate());
    }

    [Fact]
    public void The_global_tariff_is_replaced_never_retired()
    {
        Assert.Throws<InvalidOperationException>(() => Tariff().Retire("admin", "no", Now));
        var lagos = Tariff("NG", "Lagos");
        lagos.Retire("admin", "Zone merged", Now);
        Assert.Null(DeliveryTariff.Resolve([lagos], "NG", "Lagos", "NGN", Now.AddSeconds(1)));
    }

    [Fact]
    public void A_self_pickup_order_is_handed_over_by_the_tailor_never_sent_with_a_rider()
    {
        var collect = SelfPickupOrderAt(OrderStatus.ReadyForPickup);
        Assert.Equal([OrderStatus.Delivered, OrderStatus.Disputed], OrderTransitions.NextFor(collect, OrderActor.Tailor).OrderBy(s => s));
        Assert.Null(OrderTransitions.Find(collect, OrderStatus.OutForDelivery, OrderActor.System).Rule);
        Assert.Null(collect.Apply(OrderStatus.Delivered, OrderActor.Tailor, "tlr", null, Now));

        var delivered = OrderTransitionTests.Place("Senator", 30_000_00, pickup: false);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(delivered, OrderStatus.ReadyForPickup);
        Assert.Null(OrderTransitions.Find(delivered, OrderStatus.Delivered, OrderActor.Tailor).Rule);
    }

    [Fact]
    public void A_collection_code_exists_only_while_ready_and_five_misses_replace_it_and_pause_collection()
    {
        var order = SelfPickupOrderAt(OrderStatus.FittingQC);
        Assert.Null(order.CollectionCode);
        Assert.Null(order.Apply(OrderStatus.ReadyForPickup, OrderActor.Tailor, "tlr", null, Now));
        var first = order.CollectionCode!;
        var wrong = first == "1234" ? "4321" : "1234";

        for (var i = 1; i < Order.MaxCollectionAttempts; i++)
            Assert.Equal(CollectionCodeResult.WrongCode, order.CheckCollectionCode(wrong, Now));
        Assert.Equal(CollectionCodeResult.CodeReplaced, order.CheckCollectionCode(wrong, Now));
        var second = order.CollectionCode!;
        Assert.NotEqual(first, second);
        Assert.Equal(CollectionCodeResult.Locked, order.CheckCollectionCode(second, Now));
        Assert.Equal(CollectionCodeResult.Verified, order.CheckCollectionCode(second, Now + Order.CollectionLockout));

        Assert.Null(order.Apply(OrderStatus.Delivered, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(order.CollectionCode);
    }

    [Fact]
    public void A_delivery_snapshot_must_add_up_to_the_delivery_charge()
    {
        var address = new OrderAddress("1 Allen Avenue", "Ikeja", "Lagos", "NG", null, "+2348012345678", null, 6.6, 3.35);
        var pricing = new OrderPricing(2000, 8000, 0, 1000, 9000, "PRC-1", "PRC-1", "PRC-1", Now, 0, null);
        var charges = new OrderCharges(30_000_00, 0, 1, 2_300_00, 0, 0, 0, 30_000_00 + 2_300_00 + 2_000_00, 0, null, null, "NG", 0, 2_000_00);
        var wrong = new OrderDelivery(DeliveryMethod.Delivery, false, 6.45, 3.39, "DLV-1", null, 12_000, 1_800, 500_00, 1_700_00, 0, 0, 0,
            false, 0, 0, 0, 0, 0, 0);

        Assert.Throws<InvalidOperationException>(() => Order.Place(
            new OrderPlacement("cus", "TLR-1", "tlr", "DSN-1", "Senator", 30_000_00, "SET-1", "VER-1", address, null, null, pricing, charges, wrong),
            Now));
        var right = wrong with { DeliveryDistanceFeeMinor = 1_800_00 };
        Assert.Equal(2_300_00, Order.Place(
            new OrderPlacement("cus", "TLR-1", "tlr", "DSN-1", "Senator", 30_000_00, "SET-1", "VER-1", address, null, null, pricing, charges, right),
            Now).Delivery!.TotalMinor);
    }

    [Theory]
    [InlineData("1800s", 1800)]
    [InlineData("12.2s", 13)]
    [InlineData("0s", 0)]
    [InlineData("12", null)]
    [InlineData("-3s", null)]
    [InlineData(null, null)]
    public void Google_route_durations_are_read_in_whole_seconds(string? value, int? expected) =>
        Assert.Equal(expected, GoogleRoutePlanner.ParseSeconds(value));

    [Fact]
    public void Osrm_route_response_and_road_factor_fallback_estimate_work()
    {
        var parsed = GoogleRoutePlanner.ParseOsrmResponse("""{"code":"Ok","routes":[{"distance":8420.6,"duration":1145.2}]}""");
        Assert.Equal(new TailorFit.BuildingBlocks.Application.RouteEstimate(8421, 1146), parsed);
        Assert.Null(GoogleRoutePlanner.ParseOsrmResponse("""{"code":"NoRoute","routes":[]}"""));

        // Ikeja to Victoria Island (~16-22 km road estimate)
        var est = GoogleRoutePlanner.EstimateRoadDistance(
            new TailorFit.BuildingBlocks.Application.GeoCoordinate(6.6018, 3.3515),
            new TailorFit.BuildingBlocks.Application.GeoCoordinate(6.4281, 3.4219));
        Assert.InRange(est.DistanceMeters, 20_000, 35_000);
        Assert.InRange(est.DurationSeconds, 3_600, 7_000);
    }

    private static Order SelfPickupOrderAt(OrderStatus status)
    {
        var address = new OrderAddress("1 Allen Avenue", "Ikeja", "Lagos", "NG", null, "+2348012345678", null);
        var pricing = new OrderPricing(2000, 8000, 0, 1000, 9000, "PRC-1", "PRC-1", "PRC-1", Now, 0, null);
        var charges = new OrderCharges(30_000_00, 0, 0, 0, 0, 0, 0, 30_000_00, 0, null, null, "NG", 0);
        var order = Order.Place(
            new OrderPlacement("cus", "TLR-1", "tlr", "DSN-1", "Senator", 30_000_00, "SET-1", "VER-1", address, null, null, pricing, charges,
                OrderDelivery.SelfPickup(6.45, 3.39)),
            Now);
        typeof(Order).GetProperty(nameof(Order.Status), BindingFlags.Public | BindingFlags.Instance)!.SetValue(order, status);
        return order;
    }
}
