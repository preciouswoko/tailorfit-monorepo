namespace TailorFit.Modules.Measurement.Domain;

/// <summary>A value outside what people usually measure: probably a typing slip, inches typed as centimetres, or a missed digit.</summary>
public sealed record UnusualMeasurement(string Field, double ValueCm, double UsualMinCm, double UsualMaxCm);

/// <summary>
/// The usual range of each measurement in centimetres. These only warn: bodies and garments differ, so a value outside them
/// is still saved (<see cref="MeasurementValues.Validate"/> holds the hard limits). Lower limits are smaller for children.
/// </summary>
public static class UsualRanges
{
    private sealed record Usual(double AdultMin, double ChildMin, double Max);

    private static readonly IReadOnlyDictionary<string, Usual> ByField = new Dictionary<string, Usual>
    {
        [nameof(MeasurementValues.NeckCm)] = new(25, 15, 60),
        [nameof(MeasurementValues.ShoulderCm)] = new(28, 15, 75),
        [nameof(MeasurementValues.ChestCm)] = new(60, 30, 190),
        [nameof(MeasurementValues.WaistCm)] = new(45, 30, 200),
        [nameof(MeasurementValues.HipsCm)] = new(55, 30, 210),
        [nameof(MeasurementValues.SleeveCm)] = new(12, 8, 100),
        [nameof(MeasurementValues.BicepCm)] = new(15, 8, 70),
        [nameof(MeasurementValues.WristCm)] = new(10, 7, 35),
        [nameof(MeasurementValues.BackLengthCm)] = new(25, 12, 170),
        [nameof(MeasurementValues.TopLengthCm)] = new(30, 15, 180),
        [nameof(MeasurementValues.InseamCm)] = new(10, 6, 115),
        [nameof(MeasurementValues.OutseamCm)] = new(25, 12, 135),
        [nameof(MeasurementValues.ThighCm)] = new(30, 12, 115),
        [nameof(MeasurementValues.KneeCm)] = new(20, 10, 80),
        [nameof(MeasurementValues.AnkleCm)] = new(14, 8, 60),
        [nameof(MeasurementValues.HeightCm)] = new(120, 45, 230)
    };

    public static IReadOnlyList<UnusualMeasurement> Outside(MeasurementValues values, bool mayBeChild) =>
        values.Present()
            .Select(m => (m.Key, m.Value, Range: ByField[m.Key]))
            .Select(m => new UnusualMeasurement(m.Key, m.Value, mayBeChild ? m.Range.ChildMin : m.Range.AdultMin, m.Range.Max))
            .Where(m => m.ValueCm < m.UsualMinCm || m.ValueCm > m.UsualMaxCm)
            .ToList();
}
