namespace TailorFit.Modules.Orders.Domain;

/// <summary>Where on the body a hem ends. The customer picks it as a style, without measuring anything.</summary>
public enum HemLevel
{
    Waist,
    Hip,
    MidThigh,
    Knee,
    Calf,
    Ankle,
    Floor
}

/// <summary>The body measurements hem lengths are worked out from. All come from a scan, in centimetres.</summary>
public sealed record BodyHeights(double HeightCm, double BackLengthCm, double WaistToFloorCm, double CrotchToAnkleCm);

/// <summary>
/// Turns a chosen <see cref="HemLevel"/> into a length for the tailor. Only for scans: a scan measures to fixed points on
/// the body (waist to floor), while a typed length already ends where the customer wants the hem.
/// </summary>
public static class GarmentLengths
{
    /// <summary>Knee and ankle heights as a share of stature (Drillis and Contini, "Body Segment Parameters", 1966).</summary>
    private const double KneeHeightShare = 0.285;
    private const double AnkleHeightShare = 0.039;

    public static bool SuitsTrousers(HemLevel hem) => hem is HemLevel.Knee or HemLevel.Calf or HemLevel.Ankle or HemLevel.Floor;

    /// <summary>From the nape of the neck straight down to the hem.</summary>
    public static double TopCm(HemLevel hem, BodyHeights body) =>
        Round(body.BackLengthCm + body.WaistToFloorCm - HemHeightCm(hem, body));

    /// <summary>From the natural waist down the outside of the leg to the hem.</summary>
    public static double TrouserCm(HemLevel hem, BodyHeights body) => Round(body.WaistToFloorCm - HemHeightCm(hem, body));

    private static double HemHeightCm(HemLevel hem, BodyHeights body)
    {
        var ankle = AnkleHeightShare * body.HeightCm;
        var knee = KneeHeightShare * body.HeightCm;
        var crotch = body.CrotchToAnkleCm + ankle;
        return hem switch
        {
            HemLevel.Waist => body.WaistToFloorCm,
            HemLevel.Hip => crotch,
            HemLevel.MidThigh => (crotch + knee) / 2,
            HemLevel.Knee => knee,
            HemLevel.Calf => (knee + ankle) / 2,
            HemLevel.Ankle => ankle,
            HemLevel.Floor => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(hem), hem, null)
        };
    }

    private static double Round(double cm) => Math.Round(cm, 1, MidpointRounding.AwayFromZero);
}
