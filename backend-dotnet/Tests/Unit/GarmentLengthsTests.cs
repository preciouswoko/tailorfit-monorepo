using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class GarmentLengthsTests
{
    // 175 cm tall: nape 150 cm above the floor, waist 106 cm, crotch 82.8 cm, knee 49.9 cm, ankle 6.8 cm.
    private static readonly BodyHeights Body = new(HeightCm: 175, BackLengthCm: 44, WaistToFloorCm: 106, CrotchToAnkleCm: 76);

    [Theory]
    [InlineData(HemLevel.Waist, 44)]
    [InlineData(HemLevel.Hip, 67.2)]
    [InlineData(HemLevel.MidThigh, 83.7)]
    [InlineData(HemLevel.Knee, 100.1)]
    [InlineData(HemLevel.Calf, 121.7)]
    [InlineData(HemLevel.Ankle, 143.2)]
    [InlineData(HemLevel.Floor, 150)]
    public void A_top_runs_from_the_nape_to_the_chosen_hem(HemLevel hem, double expectedCm) =>
        Assert.Equal(expectedCm, GarmentLengths.TopCm(hem, Body));

    [Theory]
    [InlineData(HemLevel.Knee, 56.1)]
    [InlineData(HemLevel.Ankle, 99.2)]
    [InlineData(HemLevel.Floor, 106)]
    public void Trousers_run_from_the_waist_to_the_chosen_hem(HemLevel hem, double expectedCm) =>
        Assert.Equal(expectedCm, GarmentLengths.TrouserCm(hem, Body));

    [Fact]
    public void Trousers_never_end_above_the_knee() =>
        Assert.Equal([HemLevel.Knee, HemLevel.Calf, HemLevel.Ankle, HemLevel.Floor], Enum.GetValues<HemLevel>().Where(GarmentLengths.SuitsTrousers));
}
