using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

/// <summary>Builds responses. Document links are short-lived pre-signed GET URLs.</summary>
public sealed class RiderMapper(IObjectStorage storage)
{
    private const int DocumentLinkMinutes = 10;

    public RiderProfileResponse ToProfile(RiderProfile rider) => new(
        rider.Id,
        rider.UserId,
        rider.VehicleType.ToString(),
        rider.PlateNumber,
        rider.LicenceNumber,
        rider.LicenceExpiry,
        rider.City,
        rider.CountryCode,
        rider.Status.ToString(),
        rider.RejectionReason,
        rider.IsOnline,
        rider.OnlineSinceUtc,
        rider.LastLocationPingAtUtc,
        rider.Documents
            .OrderBy(d => d.CreatedAtUtc)
            .Select(d => new RiderDocumentResponse(
                d.Id,
                d.Type.ToString(),
                d.ContentType,
                d.CreatedAtUtc,
                Link(d.ObjectKey)))
            .ToList(),
        rider.MissingDocuments().Select(t => t.ToString()).ToList(),
        rider.SubmittedAtUtc,
        rider.ReviewedAtUtc,
        rider.CreatedAtUtc,
        rider.UpdatedAtUtc);

    public static RiderReviewSummary ToReviewSummary(RiderProfile rider) => new(
        rider.Id,
        rider.UserId,
        rider.VehicleType.ToString(),
        rider.PlateNumber,
        rider.City,
        rider.CountryCode,
        rider.Status.ToString(),
        rider.Documents.Count,
        rider.SubmittedAtUtc);

    private string? Link(string objectKey) =>
        storage.IsConfigured ? storage.CreatePresignedGetUrl(objectKey, DocumentLinkMinutes) : null;
}
