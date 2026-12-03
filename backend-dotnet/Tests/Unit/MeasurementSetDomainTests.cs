using TailorFit.Modules.Measurement.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class MeasurementSetDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static MeasurementValues Chest(double? chest) => MeasurementValues.Empty with { ChestCm = chest };

    [Fact]
    public void Values_need_at_least_one_measurement_in_range()
    {
        Assert.NotNull(MeasurementValues.Empty.Validate());
        Assert.NotNull(Chest(0.9).Validate());
        Assert.NotNull(Chest(300.1).Validate());
        Assert.NotNull(Chest(double.NaN).Validate());
        Assert.Null(Chest(96).Validate());
    }

    [Fact]
    public void Values_keep_one_decimal_place() =>
        Assert.Equal(96.5, (MeasurementValues.Empty with { ChestCm = 96.45 }).Rounded().ChestCm);

    [Fact]
    public void Each_edit_is_a_new_numbered_version_and_only_scans_are_estimates()
    {
        var set = MeasurementSet.Create("USR-1", "Me", new MeasurementEntry(MeasurementSource.Manual, Chest(96), null, "USR-1"), Now);

        var scan = set.AddVersion(new MeasurementEntry(MeasurementSource.Scan, Chest(97), null, "USR-1", "SCN-1"), Now.AddDays(1));
        var tailor = set.AddVersion(new MeasurementEntry(MeasurementSource.Tailor, Chest(98), "Let out", "USR-T"), Now.AddDays(2));

        Assert.Equal([1, 2, 3], set.Versions.Select(v => v.Number));
        Assert.Same(tailor, set.Current);
        Assert.False(set.Versions[0].IsEstimate);
        Assert.True(scan.IsEstimate);
        Assert.False(tailor.IsEstimate);
        Assert.Equal(96, set.Versions[0].Values.ChestCm);
    }

    [Fact]
    public void Invalid_entries_and_names_are_refused()
    {
        var ok = new MeasurementEntry(MeasurementSource.Manual, Chest(96), null, "USR-1");

        Assert.Throws<ArgumentException>(() => MeasurementSet.Create("USR-1", " ", ok, Now));
        Assert.Throws<ArgumentException>(() => MeasurementSet.Create("USR-1", "Me", ok with { Values = MeasurementValues.Empty }, Now));
        Assert.Throws<ArgumentException>(() => MeasurementSet.Create("USR-1", "Me", ok with { Notes = new string('n', 1001) }, Now));
    }
}
