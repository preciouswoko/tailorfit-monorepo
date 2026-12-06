namespace TailorFit.Modules.Riders.Domain;

/// <summary>
/// A private rider KYC photo: the driving licence or the vehicle with its plate visible. Only the rider and admins can
/// reach it; it is stored under a separate prefix and is never returned to customers.
/// </summary>
public sealed class RiderDocument
{
    private RiderDocument() { }

    public string Id { get; private set; } = Ids.New("RDC");
    public string RiderProfileId { get; private set; } = string.Empty;
    public RiderDocumentType Type { get; private set; }
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static RiderDocument Create(string profileId, RiderDocumentType type, string contentType, DateTimeOffset now)
    {
        var document = new RiderDocument { RiderProfileId = profileId, Type = type, ContentType = contentType, CreatedAtUtc = now };
        document.ObjectKey = $"riders/{profileId}/kyc/{document.Id}.{RiderKycRules.AllowedContentTypes[contentType]}";
        return document;
    }
}

public enum RiderDocumentType
{
    LicencePhoto,
    VehiclePhoto
}

public static class RiderKycRules
{
    public static readonly IReadOnlyList<RiderDocumentType> Required =
        [RiderDocumentType.LicencePhoto, RiderDocumentType.VehiclePhoto];

    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
    };

    public static int MaxDocumentsOf(RiderDocumentType type) => 1;
}
