namespace TailorFit.Modules.Pricing.Domain;

/// <summary>The kinds of charge a customer pays. Each can be taxed differently.</summary>
public enum ChargeKind
{
    Garment,
    Delivery,
    ServiceFee
}

/// <summary>One line of a checkout. <see cref="AmountMinor"/> is what the customer pays and already includes <see cref="TaxMinor"/>.</summary>
public sealed record ChargeLineValue(ChargeKind Kind, long AmountMinor, long TaxMinor);

public sealed record CheckoutTotals(IReadOnlyList<ChargeLineValue> Lines, long TotalMinor, long TaxMinor);

/// <summary>
/// Builds a customer's checkout from tax-inclusive prices. Tax is extracted from each line, never added:
/// tax = amount × rate ÷ (10,000 + rate), rounded half away from zero to the nearest minor unit, per line.
/// </summary>
public static class CheckoutCalculator
{
    public static CheckoutTotals Calculate(
        long garmentMinor, long deliveryFeePerLegMinor, int deliveryLegs, int serviceFeeBps, TaxRule? tax)
    {
        if (garmentMinor <= 0) throw new ArgumentOutOfRangeException(nameof(garmentMinor));
        if (deliveryFeePerLegMinor < 0 || deliveryLegs < 0 || serviceFeeBps < 0) throw new ArgumentOutOfRangeException(nameof(deliveryLegs));

        var amounts = new List<(ChargeKind Kind, long Amount)>
        {
            (ChargeKind.Garment, garmentMinor),
            (ChargeKind.Delivery, checked(deliveryFeePerLegMinor * deliveryLegs)),
            (ChargeKind.ServiceFee, Percent(garmentMinor, serviceFeeBps))
        };

        var lines = amounts
            .Where(a => a.Amount > 0)
            .Select(a => new ChargeLineValue(a.Kind, a.Amount, tax is not null && tax.Taxes(a.Kind) ? IncludedTax(a.Amount, tax.RateBps) : 0))
            .ToList();
        return new CheckoutTotals(lines, lines.Sum(l => l.AmountMinor), lines.Sum(l => l.TaxMinor));
    }

    /// <summary>The tax already inside a tax-inclusive amount.</summary>
    public static long IncludedTax(long inclusiveMinor, int rateBps) =>
        rateBps == 0 ? 0 : (long)Math.Round((decimal)inclusiveMinor * rateBps / (10_000m + rateBps), MidpointRounding.AwayFromZero);

    private static long Percent(long amountMinor, int bps) =>
        (long)Math.Round((decimal)amountMinor * bps / 10_000m, MidpointRounding.AwayFromZero);
}
