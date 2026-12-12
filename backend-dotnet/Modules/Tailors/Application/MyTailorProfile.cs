using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

public sealed class GetMyTailorProfile(ITailorProfileRepository profiles, TailorMapper mapper)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        return profile is null ? Error.NotFound(Messages.NoProfile) : mapper.ToProfile(profile, includeKycLinks: false);
    }
}

/// <summary>
/// Creates the caller's profile on first save, then updates it. A Verified tailor who changes business name or address
/// goes back to Pending for a new review, and admins are notified.
/// </summary>
public sealed class SaveMyTailorProfile(
    ITailorProfileRepository profiles, TailorMapper mapper, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(string userId, SaveTailorProfileRequest request, CancellationToken ct = default)
    {
        var details = ToDetails(request);
        if (!details.IsSuccess) return details.Error!;

        var now = clock.GetUtcNow();
        var profile = await profiles.FindByUserAsync(userId, ct);
        var sentForReview = false;
        if (profile is null)
        {
            profile = TailorProfile.Create(userId, details.Value!, now);
            profiles.Add(profile);
        }
        else
        {
            if (profile.Status == VerificationStatus.Pending && profile.ChangesIdentityDetails(details.Value!))
                return Error.Conflict("Business name and address can't be changed while verification is pending.");
            sentForReview = profile.UpdateDetails(details.Value!, now);
        }

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        if (sentForReview)
            await notifications.NotifyRoleAsync("Admin", "Tailor re-verification request",
                $"{profile.BusinessName} ({profile.Id}) changed their business name or address and is waiting for KYC review.", ct: ct);
        return mapper.ToProfile(profile, includeKycLinks: false);
    }

    private static Result<TailorDetails> ToDetails(SaveTailorProfileRequest request)
    {
        if (request.Address is null) return Error.Validation("address is required.");
        if (!WireEnum.TryParse<PriceBand>(request.PriceBand, out var priceBand))
            return Error.Validation($"priceBand must be one of {WireEnum.Names<PriceBand>()}.");

        string? businessPhone = null;
        if (Clean(request.BusinessPhone) is { } rawPhone)
        {
            businessPhone = TailorDetails.NormalizeBusinessPhone(rawPhone);
            if (businessPhone is null)
                return Error.Validation("businessPhone must be an international number with its country code, such as +2348012345678.");
        }

        var address = request.Address;
        var details = new TailorDetails(
            Clean(request.BusinessName) ?? string.Empty,
            Clean(request.Bio),
            new TailorAddress(
                Clean(address.Line) ?? string.Empty,
                Clean(address.City) ?? string.Empty,
                Clean(address.Region),
                Clean(address.CountryCode)?.ToUpperInvariant() ?? string.Empty,
                Clean(address.PostalCode)),
            new GeoPoint(request.Latitude, request.Longitude),
            priceBand,
            request.LeadTimeDays,
            request.SocialHandles is { } social
                ? SocialHandles.Normalize(social.Instagram, social.TikTok, social.Facebook, social.X, social.Website)
                : SocialHandles.None,
            businessPhone);

        var problem = details.Validate();
        return problem is null ? details : Error.Validation(problem);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
