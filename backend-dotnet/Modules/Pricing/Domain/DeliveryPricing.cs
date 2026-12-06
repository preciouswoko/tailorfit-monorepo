namespace TailorFit.Modules.Pricing.Domain;

/// <summary>One trip's customer fee, part by part. <see cref="TotalMinor"/> is what the customer pays (VAT-inclusive).</summary>
public sealed record DeliveryTripFee(
    long DistanceMeters, long BaseMinor, long DistanceFeeMinor, long HandlingMinor, long ExpressMinor, long LongDistanceMinor)
{
    public long TotalMinor => checked(BaseMinor + DistanceFeeMinor + HandlingMinor + ExpressMinor + LongDistanceMinor);
}

/// <summary>
/// The delivery formulas. Customer fee per trip = B + D × R + S (+ E when express) (+ the long-distance surcharge),
/// where D is the road distance from pickup to drop-off. The rider gets their share of each trip fee
/// (<see cref="RiderShare"/>). Amounts are rounded half away from zero to the minor unit.
/// </summary>
public static class DeliveryPricing
{
    public static DeliveryTripFee CustomerFee(DeliveryTariff tariff, long distanceMeters, bool express)
    {
        if (distanceMeters < 0) throw new ArgumentOutOfRangeException(nameof(distanceMeters));
        var longDistance = tariff.LongDistanceFromKm is { } km && distanceMeters > km * 1_000L ? tariff.LongDistanceFeeMinor : 0;
        return new DeliveryTripFee(
            distanceMeters,
            tariff.BaseFeeMinor,
            PerKm(distanceMeters, tariff.PerKmMinor),
            tariff.HandlingFeeMinor,
            express ? tariff.ExpressFeeMinor : 0,
            longDistance);
    }

    /// <summary>The rider's part of a trip fee: <paramref name="riderShareBps"/> of it (9000 = 90%); TailorFit keeps the rest.</summary>
    public static long RiderShare(long tripFeeMinor, int riderShareBps) =>
        (long)Math.Round((decimal)tripFeeMinor * riderShareBps / 10_000m, MidpointRounding.AwayFromZero);

    private static long PerKm(long meters, long perKmMinor) =>
        (long)Math.Round((decimal)meters * perKmMinor / 1_000m, MidpointRounding.AwayFromZero);
}
