using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Application;

public interface IMeasurementSetRepository
{
    /// <summary>The owner's sets with all versions, oldest set first (read-only).</summary>
    Task<IReadOnlyList<MeasurementSet>> ListOwnedAsync(string ownerUserId, CancellationToken ct = default);

    /// <summary>The owner's oldest set, tracked for changes, or null when they have none.</summary>
    Task<MeasurementSet?> FindFirstOwnedAsync(string ownerUserId, CancellationToken ct = default);

    Task<MeasurementSet?> FindOwnedAsync(string setId, string ownerUserId, CancellationToken ct = default);

    Task<MeasurementSet?> FindAsync(string setId, CancellationToken ct = default);

    Task<int> CountOwnedAsync(string ownerUserId, CancellationToken ct = default);

    Task<MeasurementVersion?> FindVersionAsync(string versionId, CancellationToken ct = default);

    /// <summary>The user who owns the set holding this version, or null when the version doesn't exist.</summary>
    Task<string?> FindOwnerOfVersionAsync(string versionId, CancellationToken ct = default);

    void Add(MeasurementSet set);

    /// <summary>Saves, or returns false when another request added a version to the same set first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class MeasurementMapper
{
    public static MeasurementValuesDto ToDto(this MeasurementValues v) => new(
        v.NeckCm, v.ShoulderCm, v.ChestCm, v.WaistCm, v.HipsCm, v.SleeveCm, v.BicepCm, v.WristCm,
        v.BackLengthCm, v.TopLengthCm, v.InseamCm, v.OutseamCm, v.ThighCm, v.KneeCm, v.AnkleCm, v.HeightCm)
    {
        StomachCm = v.StomachCm, LowerWaistCm = v.LowerWaistCm, HighHipCm = v.HighHipCm,
        UnderbustCm = v.UnderbustCm, HalfLengthCm = v.HalfLengthCm, ShoulderToBustCm = v.ShoulderToBustCm,
        ShoulderToUnderbustCm = v.ShoulderToUnderbustCm, BustSpanCm = v.BustSpanCm, AcrossChestCm = v.AcrossChestCm,
        AcrossBackCm = v.AcrossBackCm, ArmholeCm = v.ArmholeCm, HeadCm = v.HeadCm,
        ElbowCm = v.ElbowCm, ForearmCm = v.ForearmCm, ElbowLengthCm = v.ElbowLengthCm,
        SleeveHemCm = v.SleeveHemCm, CrotchDepthCm = v.CrotchDepthCm, CrotchLengthCm = v.CrotchLengthCm,
        KneeLengthCm = v.KneeLengthCm, CalfCm = v.CalfCm, TrouserBottomCm = v.TrouserBottomCm,
        JacketLengthCm = v.JacketLengthCm, SkirtLengthCm = v.SkirtLengthCm, GownLengthCm = v.GownLengthCm,
        AgbadaLengthCm = v.AgbadaLengthCm, AgbadaWidthCm = v.AgbadaWidthCm
    };

    public static MeasurementValues ToDomain(this MeasurementValuesDto v) => new(
        v.NeckCm, v.ShoulderCm, v.ChestCm, v.WaistCm, v.HipsCm, v.SleeveCm, v.BicepCm, v.WristCm,
        v.BackLengthCm, v.TopLengthCm, v.InseamCm, v.OutseamCm, v.ThighCm, v.KneeCm, v.AnkleCm, v.HeightCm)
    {
        StomachCm = v.StomachCm, LowerWaistCm = v.LowerWaistCm, HighHipCm = v.HighHipCm,
        UnderbustCm = v.UnderbustCm, HalfLengthCm = v.HalfLengthCm, ShoulderToBustCm = v.ShoulderToBustCm,
        ShoulderToUnderbustCm = v.ShoulderToUnderbustCm, BustSpanCm = v.BustSpanCm, AcrossChestCm = v.AcrossChestCm,
        AcrossBackCm = v.AcrossBackCm, ArmholeCm = v.ArmholeCm, HeadCm = v.HeadCm,
        ElbowCm = v.ElbowCm, ForearmCm = v.ForearmCm, ElbowLengthCm = v.ElbowLengthCm,
        SleeveHemCm = v.SleeveHemCm, CrotchDepthCm = v.CrotchDepthCm, CrotchLengthCm = v.CrotchLengthCm,
        KneeLengthCm = v.KneeLengthCm, CalfCm = v.CalfCm, TrouserBottomCm = v.TrouserBottomCm,
        JacketLengthCm = v.JacketLengthCm, SkirtLengthCm = v.SkirtLengthCm, GownLengthCm = v.GownLengthCm,
        AgbadaLengthCm = v.AgbadaLengthCm, AgbadaWidthCm = v.AgbadaWidthCm
    };

    public static MeasurementVersionResponse ToResponse(this MeasurementVersion v, MeasurementRelationship relationship) => new(
        v.Id, v.MeasurementSetId, v.Number, v.Source.ToString(), v.IsEstimate, v.Values.ToDto(), v.Notes, v.ScanId, v.CreatedAtUtc,
        UsualRanges.Outside(v.Values, relationship is MeasurementRelationship.Child or MeasurementRelationship.Other)
            .Select(u => new UnusualMeasurementResponse(
                char.ToLowerInvariant(u.Field[0]) + u.Field[1..], u.ValueCm, u.UsualMinCm, u.UsualMaxCm))
            .ToList());

    public static MeasurementSetSummary ToSummary(this MeasurementSet s) =>
        new(s.Id, s.Name, s.Current.ToResponse(s.Relationship), s.Versions.Count, s.UpdatedAtUtc, s.Relationship.ToString(),
            s.Gender?.ToString());

    public static MeasurementSetResponse ToResponse(this MeasurementSet s) => new(
        s.Id,
        s.Name,
        s.Current.ToResponse(s.Relationship),
        s.Versions
            .OrderByDescending(v => v.Number)
            .Select(v => new MeasurementVersionSummary(v.Id, v.Number, v.Source.ToString(), v.IsEstimate, v.CreatedAtUtc))
            .ToList(),
        s.CreatedAtUtc,
        s.UpdatedAtUtc,
        s.Relationship.ToString(),
        s.Gender?.ToString());

    /// <summary>Parses an optional relationship string (null/blank -> null). Returns false when invalid.</summary>
    public static bool TryParseRelationship(string? raw, out MeasurementRelationship? parsed)
    {
        parsed = null;
        if (string.IsNullOrWhiteSpace(raw)) return true;
        var match = Enum.GetValues<MeasurementRelationship>()
            .Select(r => (MeasurementRelationship?)r)
            .FirstOrDefault(r => string.Equals(r.ToString(), raw.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match is null) return false;
        parsed = match;
        return true;
    }

    /// <summary>Validates request input; returns the values or a validation error.</summary>
    public static Result<MeasurementValues> Parse(MeasurementValuesDto? values, string? notes)
    {
        if (values is null) return Error.Validation("values is required.");

        var domain = values.ToDomain();
        var problem = domain.Validate() ?? MeasurementEntry.ValidateNotes(notes);
        return problem is null ? domain : Error.Validation(problem);
    }

    public const string ChangedConcurrently = "The set was changed by another request. Reload and try again.";
}

public sealed class ListMyMeasurementSets(IMeasurementSetRepository sets)
{
    public async Task<IReadOnlyList<MeasurementSetSummary>> HandleAsync(string userId, CancellationToken ct = default) =>
        (await sets.ListOwnedAsync(userId, ct)).Select(s => s.ToSummary()).ToList();
}

public sealed class CreateMeasurementSet(IMeasurementSetRepository sets, TimeProvider clock)
{
    public async Task<Result<MeasurementSetResponse>> HandleAsync(string userId, CreateMeasurementSetRequest request, CancellationToken ct = default)
    {
        if (!MeasurementMapper.TryParseRelationship(request.Relationship, out var parsedRelationship))
            return Error.Validation($"relationship must be one of {string.Join(", ", Enum.GetNames<MeasurementRelationship>())}.");
        var relationship = parsedRelationship ?? MeasurementRelationship.Self;
        if (!Genders.TryParse(request.Gender, out var gender)) return Error.Validation(Genders.InvalidMessage);

        var name = string.IsNullOrWhiteSpace(request.Name) ? MeasurementSet.DefaultNameFor(relationship) : request.Name.Trim();
        if (!MeasurementSet.IsValidName(name)) return Error.Validation($"name is at most {MeasurementSet.MaxNameLength} characters.");

        var values = MeasurementMapper.Parse(request.Values, request.Notes);
        if (!values.IsSuccess) return values.Error!;

        if (await sets.CountOwnedAsync(userId, ct) >= MeasurementSet.MaxSetsPerOwner)
            return Error.Conflict($"You can keep at most {MeasurementSet.MaxSetsPerOwner} measurement sets.");

        var set = MeasurementSet.Create(
            userId, name, new MeasurementEntry(MeasurementSource.Manual, values.Value!, request.Notes, userId),
            clock.GetUtcNow(), relationship, gender);
        sets.Add(set);
        if (!await sets.TrySaveChangesAsync(ct)) return Error.Conflict(MeasurementMapper.ChangedConcurrently);
        return set.ToResponse();
    }
}

public sealed class UpdateMeasurementSet(IMeasurementSetRepository sets)
{
    public async Task<Result<MeasurementSetResponse>> HandleAsync(
        string userId, string setId, UpdateMeasurementSetRequest request, CancellationToken ct = default)
    {
        if (request.Name is null && request.Relationship is null && request.Gender is null)
            return Error.Validation("Provide name, relationship or gender to update.");
        if (request.Name is not null && !MeasurementSet.IsValidName(request.Name))
            return Error.Validation($"name must be 1 to {MeasurementSet.MaxNameLength} characters.");
        if (request.Relationship is not null && string.IsNullOrWhiteSpace(request.Relationship))
            return Error.Validation($"relationship must be one of {string.Join(", ", Enum.GetNames<MeasurementRelationship>())}.");
        if (!MeasurementMapper.TryParseRelationship(request.Relationship, out var relationship))
            return Error.Validation($"relationship must be one of {string.Join(", ", Enum.GetNames<MeasurementRelationship>())}.");

        if (!Genders.TryParse(request.Gender, out var gender) || (request.Gender is not null && gender is null))
            return Error.Validation(Genders.InvalidMessage);

        var set = await sets.FindOwnedAsync(setId, userId, ct);
        if (set is null) return Error.NotFound();

        set.UpdateProfile(request.Name, relationship, gender);
        if (!await sets.TrySaveChangesAsync(ct)) return Error.Conflict(MeasurementMapper.ChangedConcurrently);
        return set.ToResponse();
    }
}

public sealed class GetMyMeasurementSet(IMeasurementSetRepository sets)
{
    public async Task<Result<MeasurementSetResponse>> HandleAsync(string userId, string setId, CancellationToken ct = default)
    {
        var set = await sets.FindOwnedAsync(setId, userId, ct);
        return set is null ? Error.NotFound() : set.ToResponse();
    }
}

public sealed class AddMyMeasurementVersion(IMeasurementSetRepository sets, TimeProvider clock)
{
    public async Task<Result<MeasurementVersionResponse>> HandleAsync(
        string userId, string setId, AddMeasurementVersionRequest request, CancellationToken ct = default)
    {
        var values = MeasurementMapper.Parse(request.Values, request.Notes);
        if (!values.IsSuccess) return values.Error!;

        var set = await sets.FindOwnedAsync(setId, userId, ct);
        if (set is null) return Error.NotFound();

        var version = set.AddVersion(new MeasurementEntry(MeasurementSource.Manual, values.Value!, request.Notes, userId), clock.GetUtcNow());
        if (!await sets.TrySaveChangesAsync(ct)) return Error.Conflict(MeasurementMapper.ChangedConcurrently);
        return version.ToResponse(set.Relationship);
    }
}

public sealed class GetMyMeasurementVersion(IMeasurementSetRepository sets)
{
    public async Task<Result<MeasurementVersionResponse>> HandleAsync(string userId, string setId, int number, CancellationToken ct = default)
    {
        var set = await sets.FindOwnedAsync(setId, userId, ct);
        var version = set?.Versions.FirstOrDefault(v => v.Number == number);
        return version is null ? Error.NotFound() : version.ToResponse(set!.Relationship);
    }
}

/// <summary>Implements <see cref="IMeasurementSets"/> for the orders module; see its remarks on who checks access.</summary>
public sealed class MeasurementSetsForOrders(IMeasurementSetRepository sets, IUserDirectory users, TimeProvider clock) : IMeasurementSets
{
    public async Task<MeasurementVersionResponse?> FindOwnedVersionAsync(string ownerUserId, string versionId, CancellationToken ct = default) =>
        await sets.FindOwnerOfVersionAsync(versionId, ct) == ownerUserId
            ? await FindVersionAsync(versionId, ct)
            : null;

    public async Task<MeasurementVersionResponse?> FindVersionAsync(string versionId, CancellationToken ct = default)
    {
        var version = await sets.FindVersionAsync(versionId, ct);
        if (version is null) return null;
        var set = await sets.FindAsync(version.MeasurementSetId, ct);
        return version.ToResponse(set?.Relationship ?? MeasurementRelationship.Self);
    }

    public async Task<MeasurementSetMeta?> FindSetMetaAsync(string setId, CancellationToken ct = default)
    {
        var set = await sets.FindAsync(setId, ct);
        if (set is null) return null;

        var gender = set.Gender?.ToString();
        if (gender is null && set.Relationship == MeasurementRelationship.Self)
            gender = (await users.GetContactAsync(set.OwnerUserId, ct))?.Gender;
        return new MeasurementSetMeta(set.Id, set.Name, set.Relationship.ToString(), gender);
    }

    public async Task<Result<MeasurementVersionResponse>> RecordTailorVersionAsync(
        string setId, string tailorUserId, MeasurementValuesDto values, string? notes, CancellationToken ct = default)
    {
        var parsed = MeasurementMapper.Parse(values, notes);
        if (!parsed.IsSuccess) return parsed.Error!;

        var set = await sets.FindAsync(setId, ct);
        if (set is null) return Error.NotFound();

        var version = set.AddVersion(new MeasurementEntry(MeasurementSource.Tailor, parsed.Value!, notes, tailorUserId), clock.GetUtcNow());
        if (!await sets.TrySaveChangesAsync(ct)) return Error.Conflict(MeasurementMapper.ChangedConcurrently);
        return version.ToResponse(set.Relationship);
    }
}
