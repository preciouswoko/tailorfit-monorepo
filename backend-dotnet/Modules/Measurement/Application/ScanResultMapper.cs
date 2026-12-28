using System.Text.Json;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>Projects a stored <see cref="ScanJob"/> to the read contract, parsing the measurements payload.</summary>
internal static class ScanResultMapper
{
    /// <summary>A scan's estimate as measurement values, with the height the customer entered.</summary>
    internal static MeasurementValues ToValues(BodyMeasurements m, double heightCm) => new(
        NeckCm: m.NeckCm, ShoulderCm: m.ShoulderCm, ChestCm: m.ChestCm, WaistCm: m.WaistCm, HipsCm: m.HipsCm,
        SleeveCm: m.SleeveCm, BicepCm: m.BicepCm, WristCm: m.WristCm, BackLengthCm: m.BackLengthCm,
        TopLengthCm: m.TopLengthCm, InseamCm: m.InseamCm, OutseamCm: m.OutseamCm, ThighCm: m.ThighCm, KneeCm: m.KneeCm,
        AnkleCm: m.AnkleCm, HeightCm: heightCm)
    {
        StomachCm = m.StomachCm, LowerWaistCm = m.LowerWaistCm, HighHipCm = m.HighHipCm,
        UnderbustCm = m.UnderbustCm, HalfLengthCm = m.HalfLengthCm, ShoulderToBustCm = m.ShoulderToBustCm,
        ShoulderToUnderbustCm = m.ShoulderToUnderbustCm, BustSpanCm = m.BustSpanCm, AcrossChestCm = m.AcrossChestCm,
        AcrossBackCm = m.AcrossBackCm, ArmholeCm = m.ArmholeCm, HeadCm = m.HeadCm,
        ElbowCm = m.ElbowCm, ForearmCm = m.ForearmCm, ElbowLengthCm = m.ElbowLengthCm,
        SleeveHemCm = m.SleeveHemCm, CrotchDepthCm = m.CrotchDepthCm, CrotchLengthCm = m.CrotchLengthCm,
        KneeLengthCm = m.KneeLengthCm, CalfCm = m.CalfCm, TrouserBottomCm = m.TrouserBottomCm,
        JacketLengthCm = m.JacketLengthCm, SkirtLengthCm = m.SkirtLengthCm, GownLengthCm = m.GownLengthCm,
        AgbadaLengthCm = m.AgbadaLengthCm, AgbadaWidthCm = m.AgbadaWidthCm
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    internal static ScanResultResponse ToResponse(ScanJob scan) => new(
        scan.Id,
        scan.Status,
        scan.IsEstimate,
        scan.Method,
        scan.AvatarGlbUrl,
        ParseMeasurements(scan.MeasurementsJson),
        scan.ErrorMessage,
        scan.CreatedAtUtc,
        scan.CompletedAtUtc,
        scan.ConsistencyScore,
        scan.RetakeRecommended,
        scan.RetakeReasonList);

    internal static BodyMeasurements? ParseMeasurements(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? null
            : JsonSerializer.Deserialize<BodyMeasurements>(json, JsonOptions);
}
