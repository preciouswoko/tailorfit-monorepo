using System.Text.Json;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

/// <summary>Projects a stored <see cref="ScanJob"/> to the read contract, parsing the measurements payload.</summary>
internal static class ScanResultMapper
{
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
        scan.CompletedAtUtc);

    private static BodyMeasurements? ParseMeasurements(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? null
            : JsonSerializer.Deserialize<BodyMeasurements>(json, JsonOptions);
}
