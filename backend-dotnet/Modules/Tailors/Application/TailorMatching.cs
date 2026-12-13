using System.Globalization;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>
/// Ranks verified, non-blacklisted tailors for a custom order (T30, reused by T31). Uses a SQL bounding box first and
/// exact haversine filtering in memory — fine at launch volumes; replace with PostGIS spatial indexing if tailor
/// counts outgrow launch scale.
/// </summary>
public sealed class MatchTailors(
    ITailorMatchingRepository matching,
    IUserDirectory users,
    IBlacklist blacklist,
    TailorMapper mapper,
    TimeProvider clock) : ITailorMatchingService
{
    public async Task<Result<TailorMatchResults>> MatchAsync(TailorMatchQuery query, CancellationToken ct = default)
    {
        if (query.Latitude is not { } latitude || query.Longitude is not { } longitude
            || !GeoDistance.IsValidCoordinates(latitude, longitude))
        {
            return Error.Validation("latitude (-90 to 90) and longitude (-180 to 180) are required.");
        }

        DesignCategory? category = null;
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            if (!WireEnum.TryParse<DesignCategory>(query.Category, out var parsedCategory))
                return Error.Validation($"category must be one of {WireEnum.Names<DesignCategory>()}.");
            category = parsedCategory;
        }

        PriceBand? preferredBand = null;
        if (!string.IsNullOrWhiteSpace(query.PriceBand))
        {
            if (!WireEnum.TryParse<PriceBand>(query.PriceBand, out var parsedBand))
                return Error.Validation($"priceBand must be one of {WireEnum.Names<PriceBand>()}.");
            preferredBand = parsedBand;
        }

        int? maxLeadDays = null;
        if (!string.IsNullOrWhiteSpace(query.NeededBy))
        {
            if (!DateOnly.TryParseExact(query.NeededBy.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var neededDate))
                return Error.Validation("neededBy must be a valid date in YYYY-MM-DD format.");
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            if (neededDate < today)
                return Error.Validation("neededBy cannot be in the past.");
            maxLeadDays = neededDate.DayNumber - today.DayNumber;
        }

        var settings = await matching.ReadSettingsAsync(ct);

        double radiusKm = settings.StartRadiusKm;
        var widened = false;
        var blacklistCache = new Dictionary<string, bool>(StringComparer.Ordinal);
        List<(TailorMatchCandidate Candidate, double ExactDistanceKm)> qualifying;

        while (true)
        {
            var box = GeoDistance.BoundingBox(latitude, longitude, radiusKm);
            var boxCandidates = await matching.FindCandidatesInBoxAsync(box, category, maxLeadDays, ct);

            // SQL bounding box narrows the scan; exact haversine filtering in memory is fine at launch volumes.
            var withinRadius = new List<(TailorMatchCandidate Candidate, double ExactDistanceKm)>(boxCandidates.Count);
            foreach (var candidate in boxCandidates)
            {
                var distanceKm = GeoDistance.DistanceKm(latitude, longitude, candidate.Latitude, candidate.Longitude);
                if (distanceKm <= radiusKm)
                    withinRadius.Add((candidate, distanceKm));
            }

            qualifying = await ExcludeBlacklistedAsync(withinRadius, blacklistCache, ct);

            if (qualifying.Count >= settings.MinResults || radiusKm >= settings.MaxRadiusKm)
                break;

            radiusKm = Math.Min(radiusKm * 2.0, settings.MaxRadiusKm);
            widened = true;
        }

        var ranked = qualifying
            .Select(entry =>
            {
                var c = entry.Candidate;
                var score = TailorMatcher.ComputeScore(
                    new TailorScoreInput(
                        c.TailorId,
                        entry.ExactDistanceKm,
                        radiusKm,
                        c.AverageRating,
                        c.RatingCount,
                        c.PriceBand,
                        preferredBand,
                        c.LeadTimeDays),
                    settings);
                var roundedDistance = TailorMatcher.RoundDistanceKm(entry.ExactDistanceKm);
                return (
                    ExactDistanceKm: entry.ExactDistanceKm,
                    Match: new TailorMatch(
                        c.TailorId,
                        c.BusinessName,
                        c.City,
                        c.CountryCode,
                        c.PriceBand.ToString(),
                        c.LeadTimeDays,
                        mapper.PhotoLink(c.CoverPhotoObjectKey),
                        roundedDistance,
                        c.AverageRating,
                        c.RatingCount,
                        c.CompletedOrders,
                        score,
                        category is not null));
            })
            .OrderByDescending(x => x.Match.Score)
            .ThenBy(x => x.ExactDistanceKm)
            .ThenBy(x => x.Match.TailorId, StringComparer.Ordinal)
            .ToList();

        var total = ranked.Count;
        var pageItems = ranked
            .Skip(query.Page.Skip)
            .Take(query.Page.PageSize)
            .Select(x => x.Match)
            .ToList();

        return new TailorMatchResults(pageItems, query.Page.Page, query.Page.PageSize, total, radiusKm, widened);
    }

    private async Task<List<(TailorMatchCandidate Candidate, double ExactDistanceKm)>> ExcludeBlacklistedAsync(
        List<(TailorMatchCandidate Candidate, double ExactDistanceKm)> candidates,
        Dictionary<string, bool> cache,
        CancellationToken ct)
    {
        if (candidates.Count == 0) return candidates;

        var unknownUserIds = candidates
            .Select(x => x.Candidate.UserId)
            .Where(uid => !cache.ContainsKey(uid))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (unknownUserIds.Count > 0)
        {
            var contacts = await users.GetContactsAsync(unknownUserIds, ct);
            var contactByUser = contacts.ToDictionary(c => c.UserId, StringComparer.Ordinal);
            var phoneByUser = candidates
                .GroupBy(x => x.Candidate.UserId, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().Candidate.BusinessPhone, StringComparer.Ordinal);

            foreach (var userId in unknownUserIds)
            {
                contactByUser.TryGetValue(userId, out var contact);
                var businessPhone = phoneByUser.GetValueOrDefault(userId);
                var blocked = false;

                if (contact is not null)
                    blocked = await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct);

                if (!blocked && !string.IsNullOrWhiteSpace(businessPhone)
                    && !string.Equals(businessPhone, contact?.PhoneNumber, StringComparison.Ordinal))
                {
                    blocked = await blacklist.IsBlacklistedAsync(new BlacklistCheck(PhoneNumber: businessPhone), ct);
                }

                cache[userId] = blocked;
            }
        }

        return candidates.Where(x => !cache.GetValueOrDefault(x.Candidate.UserId)).ToList();
    }
}

public sealed class GetTailorMatchingSettings(ITailorMatchingRepository matching)
{
    public async Task<TailorMatchingSettingsResponse> HandleAsync(CancellationToken ct = default) =>
        TailorMatchingSettingsMapper.ToResponse(await matching.ReadSettingsAsync(ct));
}

public sealed class SaveTailorMatchingSettings(
    ITailorMatchingRepository matching,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<TailorMatchingSettingsResponse>> HandleAsync(
        string adminUserId,
        SaveTailorMatchingSettingsRequest request,
        CancellationToken ct = default)
    {
        if (request.DistanceWeight is not { } distanceWeight
            || request.RatingWeight is not { } ratingWeight
            || request.PriceWeight is not { } priceWeight
            || request.LeadTimeWeight is not { } leadTimeWeight
            || request.StartRadiusKm is not { } startRadiusKm
            || request.MaxRadiusKm is not { } maxRadiusKm
            || request.MinResults is not { } minResults
            || request.MaxLeadTimeDays is not { } maxLeadTimeDays)
        {
            return Error.Validation(
                "distanceWeight, ratingWeight, priceWeight, leadTimeWeight, startRadiusKm, maxRadiusKm, minResults, maxLeadTimeDays and reason are required.");
        }

        var validationError = TailorMatchingSettings.Validate(
            distanceWeight,
            ratingWeight,
            priceWeight,
            leadTimeWeight,
            startRadiusKm,
            maxRadiusKm,
            minResults,
            maxLeadTimeDays,
            request.Reason);
        if (validationError is not null)
            return Error.Validation(validationError);

        var trimmedReason = request.Reason!.Trim();
        var settings = await matching.GetSettingsAsync(ct);
        var before = FormatSummary(settings);
        settings.Change(
            distanceWeight,
            ratingWeight,
            priceWeight,
            leadTimeWeight,
            startRadiusKm,
            maxRadiusKm,
            minResults,
            maxLeadTimeDays,
            adminUserId,
            clock.GetUtcNow());

        if (!await matching.TrySaveChangesAsync(ct))
            return Error.Conflict("The tailor matching settings changed meanwhile. Reload and try again.");

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorMatchingSettingsChanged,
            AuditSubjectTypes.TailorMatchingSettings,
            settings.Id,
            $"{before} -> {FormatSummary(settings)}; reason={trimmedReason}",
            ct);

        return TailorMatchingSettingsMapper.ToResponse(settings);
    }

    private static string FormatSummary(TailorMatchingSettings s) =>
        $"weights=({s.DistanceWeight},{s.RatingWeight},{s.PriceWeight},{s.LeadTimeWeight}); radius={s.StartRadiusKm}-{s.MaxRadiusKm}km; minResults={s.MinResults}; maxLead={s.MaxLeadTimeDays}d";
}

internal static class TailorMatchingSettingsMapper
{
    public static TailorMatchingSettingsResponse ToResponse(TailorMatchingSettings s) => new(
        s.DistanceWeight,
        s.RatingWeight,
        s.PriceWeight,
        s.LeadTimeWeight,
        s.StartRadiusKm,
        s.MaxRadiusKm,
        s.MinResults,
        s.MaxLeadTimeDays,
        s.UpdatedAtUtc,
        s.UpdatedByUserId);
}
