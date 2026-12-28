namespace TailorFit.Modules.Measurement.Domain;

/// <summary>An earlier completed scan of the same person, as compared by <see cref="ScanConsistency"/>.</summary>
public sealed record ScanSnapshot(string ScanId, MeasurementValues Values, DateTimeOffset CompletedAtUtc);

/// <summary>
/// How well a new scan agrees with the person's recent scans, from 0 to 100, and whether to ask for a retake.
/// <see cref="Score"/> is null for a first scan, which has nothing to compare with.
/// </summary>
public sealed record ConsistencyResult(int? Score, bool RetakeRecommended, IReadOnlyList<string> RetakeReasons, string? ComparedScanId)
{
    public static readonly ConsistencyResult FirstScan = new(null, false, [], null);
}

/// <summary>
/// Scores a new scan against the same person's last few scans (T39). Each shared measurement scores 100 while it is
/// within its tolerance of the earlier scan and falls to 0 at three times the tolerance; the scan's score is the mean.
/// The new scan is compared with each of up to <see cref="MaxCompared"/> recent scans and keeps its best score, so one
/// bad earlier scan doesn't count against a good one, and a real change of body shape is accepted after one retake
/// confirms it. Below <see cref="RetakeBelow"/>, or when the height entered differs by more than 2%, the customer is asked
/// to retake.
/// </summary>
public static class ScanConsistency
{
    public const int RetakeBelow = 70;
    public const int MaxCompared = 3;
    public const int MaxReasons = 3;
    public static readonly TimeSpan Lookback = TimeSpan.FromDays(365);

    /// <summary>
    /// Allowed difference between two scans of the same person, as a fraction of the earlier value. Measurements the scan
    /// works out from others (armhole, cap size, garment lengths) are left out: they would count the same change twice.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, double> Tolerance = new Dictionary<string, double>
    {
        [nameof(MeasurementValues.HeightCm)] = 0.01,
        [nameof(MeasurementValues.ChestCm)] = 0.04,
        [nameof(MeasurementValues.WaistCm)] = 0.04,
        [nameof(MeasurementValues.HipsCm)] = 0.04,
        [nameof(MeasurementValues.ShoulderCm)] = 0.04,
        [nameof(MeasurementValues.SleeveCm)] = 0.03,
        [nameof(MeasurementValues.InseamCm)] = 0.03,
        [nameof(MeasurementValues.OutseamCm)] = 0.03,
        [nameof(MeasurementValues.BackLengthCm)] = 0.04,
        [nameof(MeasurementValues.TopLengthCm)] = 0.03,
        [nameof(MeasurementValues.NeckCm)] = 0.05,
        [nameof(MeasurementValues.BicepCm)] = 0.06,
        [nameof(MeasurementValues.WristCm)] = 0.06,
        [nameof(MeasurementValues.ThighCm)] = 0.05,
        [nameof(MeasurementValues.KneeCm)] = 0.05,
        [nameof(MeasurementValues.AnkleCm)] = 0.06,
        [nameof(MeasurementValues.StomachCm)] = 0.05,
        [nameof(MeasurementValues.LowerWaistCm)] = 0.05,
        [nameof(MeasurementValues.HighHipCm)] = 0.05,
        [nameof(MeasurementValues.UnderbustCm)] = 0.05,
        [nameof(MeasurementValues.ElbowCm)] = 0.06,
        [nameof(MeasurementValues.ForearmCm)] = 0.06,
        [nameof(MeasurementValues.ElbowLengthCm)] = 0.03,
        [nameof(MeasurementValues.CrotchDepthCm)] = 0.05,
        [nameof(MeasurementValues.KneeLengthCm)] = 0.03,
        [nameof(MeasurementValues.CalfCm)] = 0.05,
    };

    private static readonly IReadOnlyDictionary<string, string> Label = new Dictionary<string, string>
    {
        [nameof(MeasurementValues.HeightCm)] = "Height",
        [nameof(MeasurementValues.ChestCm)] = "Chest",
        [nameof(MeasurementValues.WaistCm)] = "Waist",
        [nameof(MeasurementValues.HipsCm)] = "Hips",
        [nameof(MeasurementValues.ShoulderCm)] = "Shoulder",
        [nameof(MeasurementValues.SleeveCm)] = "Sleeve",
        [nameof(MeasurementValues.InseamCm)] = "Inseam",
        [nameof(MeasurementValues.OutseamCm)] = "Outseam",
        [nameof(MeasurementValues.BackLengthCm)] = "Back length",
        [nameof(MeasurementValues.TopLengthCm)] = "Top length",
        [nameof(MeasurementValues.NeckCm)] = "Neck",
        [nameof(MeasurementValues.BicepCm)] = "Bicep",
        [nameof(MeasurementValues.WristCm)] = "Wrist",
        [nameof(MeasurementValues.ThighCm)] = "Thigh",
        [nameof(MeasurementValues.KneeCm)] = "Knee",
        [nameof(MeasurementValues.AnkleCm)] = "Ankle",
        [nameof(MeasurementValues.StomachCm)] = "Stomach",
        [nameof(MeasurementValues.LowerWaistCm)] = "Lower waist",
        [nameof(MeasurementValues.HighHipCm)] = "High hip",
        [nameof(MeasurementValues.UnderbustCm)] = "Underbust",
        [nameof(MeasurementValues.ElbowCm)] = "Elbow",
        [nameof(MeasurementValues.ForearmCm)] = "Forearm",
        [nameof(MeasurementValues.ElbowLengthCm)] = "Shoulder to elbow",
        [nameof(MeasurementValues.CrotchDepthCm)] = "Crotch depth",
        [nameof(MeasurementValues.KneeLengthCm)] = "Waist to knee",
        [nameof(MeasurementValues.CalfCm)] = "Calf",
    };

    /// <summary>Earlier scans older than <see cref="Lookback"/> or beyond the newest <see cref="MaxCompared"/> are ignored.</summary>
    public static ConsistencyResult Evaluate(MeasurementValues scan, IEnumerable<ScanSnapshot> earlier, DateTimeOffset now)
    {
        var candidates = earlier
            .Where(e => now - e.CompletedAtUtc <= Lookback)
            .OrderByDescending(e => e.CompletedAtUtc)
            .Take(MaxCompared)
            .Select(e => (Snapshot: e, Comparison: Compare(scan, e.Values)))
            .Where(c => c.Comparison is not null)
            .ToList();
        if (candidates.Count == 0) return ConsistencyResult.FirstScan;

        var best = candidates.MaxBy(c => c.Comparison!.Score);
        var comparison = best.Comparison!;
        var retake = comparison.Score < RetakeBelow || comparison.HeightChanged;
        return new ConsistencyResult(
            comparison.Score,
            retake,
            retake ? comparison.Reasons : [],
            best.Snapshot.ScanId);
    }

    private sealed record Comparison(int Score, IReadOnlyList<string> Reasons, bool HeightChanged);

    private static Comparison? Compare(MeasurementValues scan, MeasurementValues earlier)
    {
        var now = scan.Present();
        var then = earlier.Present();
        var diffs = now.Keys
            .Where(name => then.ContainsKey(name) && Tolerance.ContainsKey(name) && then[name] > 0)
            .Select(name => (Name: name, Change: (now[name] - then[name]) / then[name], Tolerance: Tolerance[name]))
            .ToList();
        // Height alone says nothing about the photos.
        if (diffs.All(d => d.Name == nameof(MeasurementValues.HeightCm))) return null;

        var score = diffs.Average(d => FieldScore(Math.Abs(d.Change), d.Tolerance));
        var reasons = diffs
            .Where(d => Math.Abs(d.Change) > d.Tolerance)
            .OrderByDescending(d => Math.Abs(d.Change) / d.Tolerance)
            .Take(MaxReasons)
            .Select(Describe)
            .ToList();
        // Every photo measurement is scaled by the height entered, so a different height is worth a retake on its own.
        var heightChanged = diffs.Any(d => d.Name == nameof(MeasurementValues.HeightCm) && Math.Abs(d.Change) > 2 * d.Tolerance);
        return new Comparison((int)Math.Round(score, MidpointRounding.AwayFromZero), reasons, heightChanged);
    }

    private static double FieldScore(double change, double tolerance) =>
        change <= tolerance ? 100 : Math.Max(0, 100 * (1 - (change - tolerance) / (2 * tolerance)));

    private static string Describe((string Name, double Change, double Tolerance) d)
    {
        if (d.Name == nameof(MeasurementValues.HeightCm))
            return "The height you entered is different from your earlier scan. Check it before retaking.";
        var percent = (int)Math.Round(Math.Abs(d.Change) * 100, MidpointRounding.AwayFromZero);
        var direction = d.Change > 0 ? "larger" : "smaller";
        return $"{Label[d.Name]} came out {percent}% {direction} than your earlier scan.";
    }
}
