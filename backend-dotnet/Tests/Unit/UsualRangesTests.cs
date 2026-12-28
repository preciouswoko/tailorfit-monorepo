using TailorFit.Modules.Measurement.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Values outside what people usually measure are pointed out, never refused.</summary>
public class UsualRangesTests
{
    [Fact]
    public void Ordinary_adult_values_raise_nothing()
    {
        var values = MeasurementValues.Empty with { ChestCm = 96, WaistCm = 82, WristCm = 17, HeightCm = 175, InseamCm = 78 };
        Assert.Empty(UsualRanges.Outside(values, mayBeChild: false));
    }

    [Fact]
    public void A_missed_digit_or_inches_typed_as_centimetres_stands_out()
    {
        var unusual = UsualRanges.Outside(MeasurementValues.Empty with { ChestCm = 38, HeightCm = 17.5, WaistCm = 82 }, mayBeChild: false);
        Assert.Equal([nameof(MeasurementValues.ChestCm), nameof(MeasurementValues.HeightCm)], unusual.Select(u => u.Field).Order());
        Assert.Equal(38, unusual.Single(u => u.Field == nameof(MeasurementValues.ChestCm)).ValueCm);
    }

    [Fact]
    public void A_childs_small_values_are_usual_for_a_child()
    {
        var baby = MeasurementValues.Empty with { ChestCm = 44, HeightCm = 69, WaistCm = 43 };
        Assert.Empty(UsualRanges.Outside(baby, mayBeChild: true));
        Assert.Equal(3, UsualRanges.Outside(baby, mayBeChild: false).Count);
    }

    [Fact]
    public void Every_measurement_has_a_usual_range()
    {
        var fields = typeof(MeasurementValues).GetProperties().Where(p => p.PropertyType == typeof(double?)).ToList();
        var values = MeasurementValues.Empty with { };
        foreach (var field in fields) field.SetValue(values, 299.0);

        Assert.Equal(42, fields.Count);
        Assert.Equal(fields.Select(f => f.Name).Order(), UsualRanges.Outside(values, mayBeChild: true).Select(u => u.Field).Order());
    }
}
