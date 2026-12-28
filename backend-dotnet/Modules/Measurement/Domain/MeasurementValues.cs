namespace TailorFit.Modules.Measurement.Domain;

/// <summary>
/// The 42 measurements a tailor works from, in centimetres: one list for every garment and for men, women and children.
/// Any may be missing, but a version holds at least one. Values are kept to one decimal place.
/// </summary>
public sealed record MeasurementValues(
    double? NeckCm,
    double? ShoulderCm,
    double? ChestCm,
    double? WaistCm,
    double? HipsCm,
    double? SleeveCm,
    double? BicepCm,
    double? WristCm,
    double? BackLengthCm,
    double? TopLengthCm,
    double? InseamCm,
    double? OutseamCm,
    double? ThighCm,
    double? KneeCm,
    double? AnkleCm,
    double? HeightCm)
{
    /// <summary>Around the fullest part of the stomach (body or belly).</summary>
    public double? StomachCm { get; init; }

    /// <summary>Around where trousers or a skirt sit, below the natural waist.</summary>
    public double? LowerWaistCm { get; init; }

    /// <summary>Around the hip bones, between waist and hips (upper hip).</summary>
    public double? HighHipCm { get; init; }

    /// <summary>Around the ribs just under the bust (round underbust).</summary>
    public double? UnderbustCm { get; init; }

    /// <summary>From the shoulder beside the neck, over the chest, to the waist.</summary>
    public double? HalfLengthCm { get; init; }

    /// <summary>From the shoulder beside the neck to the bust point.</summary>
    public double? ShoulderToBustCm { get; init; }

    /// <summary>From the shoulder beside the neck to just under the bust.</summary>
    public double? ShoulderToUnderbustCm { get; init; }

    /// <summary>Between the two bust points.</summary>
    public double? BustSpanCm { get; init; }

    /// <summary>Across the front from armhole to armhole.</summary>
    public double? AcrossChestCm { get; init; }

    /// <summary>Across the shoulder blades from armhole to armhole.</summary>
    public double? AcrossBackCm { get; init; }

    /// <summary>Around the shoulder joint and under the arm.</summary>
    public double? ArmholeCm { get; init; }

    /// <summary>Around the head where a cap sits.</summary>
    public double? HeadCm { get; init; }

    /// <summary>Around the elbow.</summary>
    public double? ElbowCm { get; init; }

    /// <summary>Around the fullest part of the forearm.</summary>
    public double? ForearmCm { get; init; }

    /// <summary>From the shoulder bone to the elbow.</summary>
    public double? ElbowLengthCm { get; init; }

    /// <summary>Around the finished sleeve opening.</summary>
    public double? SleeveHemCm { get; init; }

    /// <summary>From the waist straight down to the crotch (rise).</summary>
    public double? CrotchDepthCm { get; init; }

    /// <summary>From the front waist, between the legs, to the back waist.</summary>
    public double? CrotchLengthCm { get; init; }

    /// <summary>From the waist to the knee.</summary>
    public double? KneeLengthCm { get; init; }

    /// <summary>Around the fullest part of the calf.</summary>
    public double? CalfCm { get; init; }

    /// <summary>Around the finished trouser opening.</summary>
    public double? TrouserBottomCm { get; init; }

    /// <summary>From the nape to the hem of a suit jacket.</summary>
    public double? JacketLengthCm { get; init; }

    /// <summary>From the waist to the hem of a skirt or wrapper.</summary>
    public double? SkirtLengthCm { get; init; }

    /// <summary>From the shoulder to the hem of a gown or full-length dress.</summary>
    public double? GownLengthCm { get; init; }

    /// <summary>From the shoulder to the hem of an agbada.</summary>
    public double? AgbadaLengthCm { get; init; }

    /// <summary>From wrist to wrist across the shoulders with the arms out.</summary>
    public double? AgbadaWidthCm { get; init; }

    public const double MinCm = 1;
    public const double MaxCm = 300;

    public static readonly MeasurementValues Empty = new(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private IEnumerable<(string Name, double? Value)> Fields()
    {
        yield return (nameof(NeckCm), NeckCm);
        yield return (nameof(ShoulderCm), ShoulderCm);
        yield return (nameof(ChestCm), ChestCm);
        yield return (nameof(WaistCm), WaistCm);
        yield return (nameof(HipsCm), HipsCm);
        yield return (nameof(SleeveCm), SleeveCm);
        yield return (nameof(BicepCm), BicepCm);
        yield return (nameof(WristCm), WristCm);
        yield return (nameof(BackLengthCm), BackLengthCm);
        yield return (nameof(TopLengthCm), TopLengthCm);
        yield return (nameof(InseamCm), InseamCm);
        yield return (nameof(OutseamCm), OutseamCm);
        yield return (nameof(ThighCm), ThighCm);
        yield return (nameof(KneeCm), KneeCm);
        yield return (nameof(AnkleCm), AnkleCm);
        yield return (nameof(HeightCm), HeightCm);
        yield return (nameof(StomachCm), StomachCm);
        yield return (nameof(LowerWaistCm), LowerWaistCm);
        yield return (nameof(HighHipCm), HighHipCm);
        yield return (nameof(UnderbustCm), UnderbustCm);
        yield return (nameof(HalfLengthCm), HalfLengthCm);
        yield return (nameof(ShoulderToBustCm), ShoulderToBustCm);
        yield return (nameof(ShoulderToUnderbustCm), ShoulderToUnderbustCm);
        yield return (nameof(BustSpanCm), BustSpanCm);
        yield return (nameof(AcrossChestCm), AcrossChestCm);
        yield return (nameof(AcrossBackCm), AcrossBackCm);
        yield return (nameof(ArmholeCm), ArmholeCm);
        yield return (nameof(HeadCm), HeadCm);
        yield return (nameof(ElbowCm), ElbowCm);
        yield return (nameof(ForearmCm), ForearmCm);
        yield return (nameof(ElbowLengthCm), ElbowLengthCm);
        yield return (nameof(SleeveHemCm), SleeveHemCm);
        yield return (nameof(CrotchDepthCm), CrotchDepthCm);
        yield return (nameof(CrotchLengthCm), CrotchLengthCm);
        yield return (nameof(KneeLengthCm), KneeLengthCm);
        yield return (nameof(CalfCm), CalfCm);
        yield return (nameof(TrouserBottomCm), TrouserBottomCm);
        yield return (nameof(JacketLengthCm), JacketLengthCm);
        yield return (nameof(SkirtLengthCm), SkirtLengthCm);
        yield return (nameof(GownLengthCm), GownLengthCm);
        yield return (nameof(AgbadaLengthCm), AgbadaLengthCm);
        yield return (nameof(AgbadaWidthCm), AgbadaWidthCm);
    }

    /// <summary>The measurements that have a value, by field name (for example "WaistCm").</summary>
    public IReadOnlyDictionary<string, double> Present() =>
        Fields().Where(f => f.Value is not null).ToDictionary(f => f.Name, f => f.Value!.Value);

    /// <summary>Returns the first rule this violates, or null when valid.</summary>
    public string? Validate()
    {
        if (Fields().All(f => f.Value is null)) return "At least one measurement is required.";

        var outOfRange = Fields().FirstOrDefault(f => f.Value is { } v && (double.IsNaN(v) || v < MinCm || v > MaxCm));
        return outOfRange.Name is null
            ? null
            : $"{char.ToLowerInvariant(outOfRange.Name[0])}{outOfRange.Name[1..]} must be between {MinCm} and {MaxCm} cm.";
    }

    public MeasurementValues Rounded() => new(
        R(NeckCm), R(ShoulderCm), R(ChestCm), R(WaistCm), R(HipsCm), R(SleeveCm), R(BicepCm), R(WristCm),
        R(BackLengthCm), R(TopLengthCm), R(InseamCm), R(OutseamCm), R(ThighCm), R(KneeCm), R(AnkleCm), R(HeightCm))
    {
        StomachCm = R(StomachCm), LowerWaistCm = R(LowerWaistCm), HighHipCm = R(HighHipCm),
        UnderbustCm = R(UnderbustCm), HalfLengthCm = R(HalfLengthCm), ShoulderToBustCm = R(ShoulderToBustCm),
        ShoulderToUnderbustCm = R(ShoulderToUnderbustCm), BustSpanCm = R(BustSpanCm), AcrossChestCm = R(AcrossChestCm),
        AcrossBackCm = R(AcrossBackCm), ArmholeCm = R(ArmholeCm), HeadCm = R(HeadCm),
        ElbowCm = R(ElbowCm), ForearmCm = R(ForearmCm), ElbowLengthCm = R(ElbowLengthCm),
        SleeveHemCm = R(SleeveHemCm), CrotchDepthCm = R(CrotchDepthCm), CrotchLengthCm = R(CrotchLengthCm),
        KneeLengthCm = R(KneeLengthCm), CalfCm = R(CalfCm), TrouserBottomCm = R(TrouserBottomCm),
        JacketLengthCm = R(JacketLengthCm), SkirtLengthCm = R(SkirtLengthCm), GownLengthCm = R(GownLengthCm),
        AgbadaLengthCm = R(AgbadaLengthCm), AgbadaWidthCm = R(AgbadaWidthCm)
    };

    private static double? R(double? value) => value is { } v ? Math.Round(v, 1, MidpointRounding.AwayFromZero) : null;
}
