namespace TailorFit.Modules.Pricing.Domain;

/// <summary>The kinds of charge a customer pays. Each can be taxed differently.</summary>
public enum ChargeKind
{
    Garment,
    Delivery,
    ServiceFee,

    /// <summary>The refundable delivery extras buffer: a deposit, not a sale, so never taxed.</summary>
    DeliveryExtras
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
        long garmentMinor, long deliveryMinor, int serviceFeeBps, TaxRule? tax, long deliveryExtrasMinor = 0)
    {
        if (garmentMinor <= 0) throw new ArgumentOutOfRangeException(nameof(garmentMinor));
        if (deliveryMinor < 0 || serviceFeeBps < 0 || deliveryExtrasMinor < 0) throw new ArgumentOutOfRangeException(nameof(deliveryMinor));

        var amounts = new List<(ChargeKind Kind, long Amount)>
        {
            (ChargeKind.Garment, garmentMinor),
            (ChargeKind.Delivery, deliveryMinor),
            (ChargeKind.ServiceFee, Percent(garmentMinor, serviceFeeBps)),
            (ChargeKind.DeliveryExtras, deliveryExtrasMinor)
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
