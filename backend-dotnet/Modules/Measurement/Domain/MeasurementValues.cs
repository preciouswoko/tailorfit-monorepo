namespace TailorFit.Modules.Measurement.Domain;

/// <summary>
/// The 16 body measurements a tailor works from, in centimetres. Any may be missing (a scan fills only some),
/// but a version holds at least one. Values are kept to one decimal place.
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
        R(BackLengthCm), R(TopLengthCm), R(InseamCm), R(OutseamCm), R(ThighCm), R(KneeCm), R(AnkleCm), R(HeightCm));

    private static double? R(double? value) => value is { } v ? Math.Round(v, 1, MidpointRounding.AwayFromZero) : null;
}
