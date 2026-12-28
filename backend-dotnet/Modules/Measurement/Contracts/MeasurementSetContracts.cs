using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Measurement.Contracts;

/// <summary>The 42 measurements in centimetres. Clients showing inches convert before sending.</summary>
public record MeasurementValuesDto(
    double? NeckCm = null,
    double? ShoulderCm = null,
    double? ChestCm = null,
    double? WaistCm = null,
    double? HipsCm = null,
    double? SleeveCm = null,
    double? BicepCm = null,
    double? WristCm = null,
    double? BackLengthCm = null,
    double? TopLengthCm = null,
    double? InseamCm = null,
    double? OutseamCm = null,
    double? ThighCm = null,
    double? KneeCm = null,
    double? AnkleCm = null,
    double? HeightCm = null)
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
}

/// <summary>Creates a set with its first (Manual) version. <see cref="Name"/> defaults from <see cref="Relationship"/> ("My measurements" for Self).</summary>
public record CreateMeasurementSetRequest(string? Name, MeasurementValuesDto Values, string? Notes = null, string? Relationship = null, string? Gender = null);

/// <summary>
/// Renames a saved profile or updates its relationship (Self, Spouse, Child, Parent, Other) or gender (Male, Female)
/// without adding a version.
/// </summary>
public record UpdateMeasurementSetRequest(string? Name = null, string? Relationship = null, string? Gender = null);

/// <summary>Adds a new Manual version. It replaces every value, so send all of them, not just the changed ones.</summary>
public record AddMeasurementVersionRequest(MeasurementValuesDto Values, string? Notes = null);

/// <summary>
/// A saved value outside what people usually measure, so the customer and tailor can check it. Field is the value's name as
/// sent, for example "wristCm".
/// </summary>
public record UnusualMeasurementResponse(string Field, double ValueCm, double UsualMinCm, double UsualMaxCm);

/// <summary>
/// One immutable version. <see cref="Source"/> is Manual, Scan or Tailor; Scan versions are estimates. <see cref="Unusual"/>
/// lists values worth checking; it is empty when none stand out.
/// </summary>
public record MeasurementVersionResponse(
    string VersionId,
    string SetId,
    int Number,
    string Source,
    bool IsEstimate,
    MeasurementValuesDto Values,
    string? Notes,
    string? ScanId,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<UnusualMeasurementResponse>? Unusual = null);

public record MeasurementVersionSummary(string VersionId, int Number, string Source, bool IsEstimate, DateTimeOffset CreatedAtUtc);

public record MeasurementSetSummary(
    string SetId,
    string Name,
    MeasurementVersionResponse Current,
    int VersionCount,
    DateTimeOffset UpdatedAtUtc,
    string Relationship = "Self",
    string? Gender = null);

/// <summary>A set with its current values and its full history, newest first.</summary>
public record MeasurementSetResponse(
    string SetId,
    string Name,
    MeasurementVersionResponse Current,
    IReadOnlyList<MeasurementVersionSummary> Versions,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string Relationship = "Self",
    string? Gender = null);

/// <summary>Minimal profile identity so orders can show who a garment is being tailored for.</summary>
public record MeasurementSetMeta(string SetId, string Name, string Relationship, string? Gender = null);

/// <summary>
/// For the orders module. Measurement has no idea who is on which order, so it offers no tailor endpoint: orders check
/// that the caller is on the order and then read or record through this contract. That keeps tailors limited to the
/// sets attached to their own orders.
/// </summary>
public interface IMeasurementSets
{
    /// <summary>The version if <paramref name="ownerUserId"/> owns it (use when a customer places an order).</summary>
    Task<MeasurementVersionResponse?> FindOwnedVersionAsync(string ownerUserId, string versionId, CancellationToken ct = default);

    /// <summary>Any version by id. The caller must already have checked that the requester may see it.</summary>
    Task<MeasurementVersionResponse?> FindVersionAsync(string versionId, CancellationToken ct = default);

    /// <summary>
    /// Who a set is for, or null when missing. The owner's own set without a gender uses the one on their account.
    /// </summary>
    Task<MeasurementSetMeta?> FindSetMetaAsync(string setId, CancellationToken ct = default);

    /// <summary>
    /// A tailor's corrected measurements, added as a new version of the customer's set. The caller must already have
    /// checked that the tailor is on an order for that set.
    /// </summary>
    Task<Result<MeasurementVersionResponse>> RecordTailorVersionAsync(
        string setId, string tailorUserId, MeasurementValuesDto values, string? notes, CancellationToken ct = default);
}
