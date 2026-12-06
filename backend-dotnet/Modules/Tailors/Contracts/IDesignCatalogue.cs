namespace TailorFit.Modules.Tailors.Contracts;

/// <summary>What orders may ask of the catalogue. Orders copy these values when placed, so later edits don't change them.</summary>
public interface IDesignCatalogue
{
    /// <summary>The design when a customer can order it now (Published, available, tailor Verified), otherwise null.</summary>
    Task<OrderableDesign?> FindOrderableAsync(string designId, CancellationToken ct = default);

    /// <summary>Counts a completed order towards best sellers.</summary>
    Task RecordCompletedOrderAsync(string designId, CancellationToken ct = default);

    /// <summary>Adds a 1 to 5 star rating to the design's average.</summary>
    Task RecordRatingAsync(string designId, int stars, CancellationToken ct = default);
}

/// <summary>A design a customer can order now, with where its tailor works (delivery is priced from there).</summary>
public record OrderableDesign(
    string DesignId,
    string TailorId,
    string TailorUserId,
    string Title,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    double TailorLatitude,
    double TailorLongitude,
    string TailorCity,
    string TailorCountryCode);
