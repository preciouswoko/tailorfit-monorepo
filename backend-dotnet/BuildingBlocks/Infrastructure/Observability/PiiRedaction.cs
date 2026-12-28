using System.Text.RegularExpressions;

namespace TailorFit.BuildingBlocks.Infrastructure.Observability;

/// <summary>
/// Masks personal data, credentials, and pre-signed URLs before log events reach any sink (NDPA).
/// Safe identifiers (userId, orderId, tripId, scanId, paymentReference) are preserved for searching.
/// </summary>
public static partial class PiiRedaction
{
    public const string Placeholder = "[redacted]";

    private static readonly HashSet<string> SafePropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "service", "environment", "traceId", "spanId", "userId", "role",
        "orderId", "tripId", "scanId", "paymentReference", "reference",
        "payoutId", "refundId", "legId", "offerId", "ticketId",
        "requestMethod", "routeTemplate", "statusCode", "elapsed",
        "stage", "kind", "count", "status", "sourceContext", "provider"
    };

    private static readonly string[] SensitivePropertyFragments =
    [
        "password",
        "passwd",
        "secret",
        "token",
        "jwt",
        "authorization",
        "cookie",
        "signature",
        "handovercode",
        "pickupcode",
        "dropoffcode",
        "pin",
        "email",
        "phone",
        "street",
        "address",
        "accountnumber",
        "bankaccount",
        "idnumber",
        "latitude",
        "longitude",
        "measurement",
        "chestcm",
        "waistcm",
        "hipscm",
        "shouldercm",
        "sleevecm",
        "neckcm",
        "inseamcm",
        "bicepcm",
        "wristcm",
        "backlengthcm",
        "toplengthcm",
        "outseamcm",
        "thighcm",
        "kneecm",
        "anklecm",
        "heightcm",
        "stomachcm",
        "lowerwaistcm",
        "highhipcm",
        "underbustcm",
        "halflengthcm",
        "shouldertobustcm",
        "shouldertounderbustcm",
        "bustspancm",
        "acrosschestcm",
        "acrossbackcm",
        "armholecm",
        "headcm",
        "elbowcm",
        "forearmcm",
        "elbowlengthcm",
        "sleevehemcm",
        "crotchdepthcm",
        "crotchlengthcm",
        "kneelengthcm",
        "calfcm",
        "trouserbottomcm",
        "jacketlengthcm",
        "skirtlengthcm",
        "gownlengthcm",
        "agbadalengthcm",
        "agbadawidthcm",
        "weightkg",
        "frontimageurl",
        "sideimageurl",
        "uploadurl",
        "downloadurl",
        "presignedurl"
    ];

    public static bool IsSensitivePropertyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (SafePropertyNames.Contains(name)) return false;
        foreach (var fragment in SensitivePropertyFragments)
        {
            if (name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static string Mask(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var masked = SignedUrlRegex().Replace(input, Placeholder);
        masked = JwtRegex().Replace(masked, Placeholder);
        masked = BearerRegex().Replace(masked, Placeholder);
        masked = PaystackSecretRegex().Replace(masked, Placeholder);
        masked = SharedWishlistLinkRegex().Replace(masked, Placeholder);
        masked = EmailRegex().Replace(masked, Placeholder);
        masked = NigerianPhoneRegex().Replace(masked, Placeholder);
        masked = InternationalPhoneRegex().Replace(masked, Placeholder);
        return masked;
    }

    // Order matters: strip signed URLs before emails/phones so query parameters are masked as one unit.
    [GeneratedRegex(
        @"https?://[^\s""'<>]*?(?:X-Amz-Signature|X-Amz-Credential|X-Amz-Security-Token|X-Goog-Signature|X-Goog-Credential|signature=|sig=)[^\s""'<>]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SignedUrlRegex();

    [GeneratedRegex(
        @"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex JwtRegex();

    [GeneratedRegex(
        @"\b(?:Authorization\s*[:=]\s*)?Bearer\s+[A-Za-z0-9._~+/=-]{6,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(
        @"\bsk_(?:live|test)_[A-Za-z0-9]{8,}\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex PaystackSecretRegex();

    // The secret in a wishlist link opens the list without signing in. Matches the API path and the page's /w/ path.
    [GeneratedRegex(
        @"(?<=/shared-wishlists/|/w/)[A-Za-z0-9_-]{16,}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SharedWishlistLinkRegex();

    [GeneratedRegex(
        @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();

    // Matches Nigerian mobile formats: +2348012345678, 2348012345678, 08012345678, +234 801 234 5678, 0801-234-5678.
    [GeneratedRegex(
        @"(?<!\w)(?:\+?234[\s-]?0?|0)[789][01]\d(?:[\s-]?\d){7}(?!\w)",
        RegexOptions.CultureInvariant)]
    private static partial Regex NigerianPhoneRegex();

    // Matches E.164 international phone numbers with a leading '+' and 8 to 15 total digits.
    [GeneratedRegex(
        @"(?<!\w)\+[1-9]\d{1,3}(?:[\s-]?\d){6,12}(?!\w)",
        RegexOptions.CultureInvariant)]
    private static partial Regex InternationalPhoneRegex();
}
