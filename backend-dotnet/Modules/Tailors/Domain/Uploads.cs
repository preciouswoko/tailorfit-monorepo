namespace TailorFit.Modules.Tailors.Domain;

/// <summary>A showcase photo on a tailor's public profile, stored privately and served by pre-signed URL.</summary>
public sealed class TailorPhoto
{
    private TailorPhoto() { }

    public string Id { get; private set; } = Ids.New("PHO");
    public string TailorProfileId { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
    };

    internal static TailorPhoto Create(string profileId, string contentType, DateTimeOffset now)
    {
        var photo = new TailorPhoto { TailorProfileId = profileId, ContentType = contentType, CreatedAtUtc = now };
        photo.ObjectKey = $"tailors/{profileId}/photos/{photo.Id}.{AllowedContentTypes[contentType]}";
        return photo;
    }
}

/// <summary>
/// A KYC document (identity, business registration or portfolio). Personal data: only the owner and admins can
/// reach it, it is stored under a separate prefix, and it is never shown to customers.
/// </summary>
public sealed class KycDocument
{
    private KycDocument() { }

    public string Id { get; private set; } = Ids.New("KYC");
    public string TailorProfileId { get; private set; } = string.Empty;
    public KycDocumentType Type { get; private set; }
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static KycDocument Create(string profileId, KycDocumentType type, string contentType, DateTimeOffset now)
    {
        var document = new KycDocument { TailorProfileId = profileId, Type = type, ContentType = contentType, CreatedAtUtc = now };
        document.ObjectKey = $"kyc/{profileId}/{document.Id}.{KycRules.AllowedContentTypes[contentType]}";
        return document;
    }
}

/// <summary>
/// GovernmentId: passport, national ID or driver's licence (front and back). BusinessRegistration: for example a CAC
/// certificate in Nigeria; optional because not every tailor is a registered business. Portfolio: past work.
/// </summary>
public enum KycDocumentType
{
    GovernmentId,
    BusinessRegistration,
    Portfolio
}

public static class KycRules
{
    public static readonly IReadOnlyList<KycDocumentType> Required = [KycDocumentType.GovernmentId, KycDocumentType.Portfolio];

    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["application/pdf"] = "pdf",
    };

    public static int MaxDocumentsOf(KycDocumentType type) => type == KycDocumentType.Portfolio ? 5 : 2;
}
