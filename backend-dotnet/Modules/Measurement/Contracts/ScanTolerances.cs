namespace TailorFit.Modules.Measurement.Contracts;

/// <summary>
/// How far a scan may be from the true body measurement and still count as right, in centimetres. The same limits as the
/// accuracy study (docs/adr/0002-body-measurement-model.md); change them there, here and in scan_accuracy_report.py.
/// Garment sizes such as agbada length are left out: they are a choice, so a scan cannot have them wrong.
/// </summary>
public static class ScanTolerances
{
    private static readonly IReadOnlyDictionary<string, (double Cm, Func<MeasurementValuesDto, double?> Read)> Fields =
        new Dictionary<string, (double, Func<MeasurementValuesDto, double?>)>(StringComparer.OrdinalIgnoreCase)
        {
            ["chestCm"] = (3.0, v => v.ChestCm),
            ["waistCm"] = (3.0, v => v.WaistCm),
            ["hipsCm"] = (3.0, v => v.HipsCm),
            ["thighCm"] = (2.5, v => v.ThighCm),
            ["sleeveCm"] = (2.5, v => v.SleeveCm),
            ["inseamCm"] = (2.5, v => v.InseamCm),
            ["outseamCm"] = (2.5, v => v.OutseamCm),
            ["topLengthCm"] = (2.5, v => v.TopLengthCm),
            ["shoulderCm"] = (2.0, v => v.ShoulderCm),
            ["bicepCm"] = (2.0, v => v.BicepCm),
            ["kneeCm"] = (2.0, v => v.KneeCm),
            ["backLengthCm"] = (2.0, v => v.BackLengthCm),
            ["neckCm"] = (1.5, v => v.NeckCm),
            ["ankleCm"] = (1.5, v => v.AnkleCm),
            ["wristCm"] = (1.0, v => v.WristCm),
            ["stomachCm"] = (3.0, v => v.StomachCm),
            ["lowerWaistCm"] = (3.0, v => v.LowerWaistCm),
            ["highHipCm"] = (3.0, v => v.HighHipCm),
            ["underbustCm"] = (3.0, v => v.UnderbustCm),
            ["halfLengthCm"] = (2.0, v => v.HalfLengthCm),
            ["shoulderToBustCm"] = (2.0, v => v.ShoulderToBustCm),
            ["shoulderToUnderbustCm"] = (2.0, v => v.ShoulderToUnderbustCm),
            ["bustSpanCm"] = (1.5, v => v.BustSpanCm),
            ["acrossChestCm"] = (2.0, v => v.AcrossChestCm),
            ["acrossBackCm"] = (2.0, v => v.AcrossBackCm),
            ["armholeCm"] = (2.5, v => v.ArmholeCm),
            ["headCm"] = (1.5, v => v.HeadCm),
            ["elbowCm"] = (1.5, v => v.ElbowCm),
            ["forearmCm"] = (1.5, v => v.ForearmCm),
            ["elbowLengthCm"] = (2.0, v => v.ElbowLengthCm),
            ["crotchDepthCm"] = (2.0, v => v.CrotchDepthCm),
            ["crotchLengthCm"] = (3.0, v => v.CrotchLengthCm),
            ["kneeLengthCm"] = (2.5, v => v.KneeLengthCm),
            ["calfCm"] = (2.0, v => v.CalfCm)
        };

    public static IEnumerable<string> Names => Fields.Keys;

    /// <summary>The scanned value and its tolerance, or null when the name is unknown or the scan has no such value.</summary>
    public static (double ScannedCm, double ToleranceCm)? Find(MeasurementValuesDto scanned, string? field) =>
        field is not null && Fields.TryGetValue(field.Trim(), out var known) && known.Read(scanned) is { } value ? (value, known.Cm) : null;
}
