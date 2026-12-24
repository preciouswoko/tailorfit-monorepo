using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Measurement.Domain;

/// <summary>Who a measurement profile belongs to, so a customer can order for themselves or family from any tailor.</summary>
public enum MeasurementRelationship
{
    Self,
    Spouse,
    Child,
    Parent,
    Other
}

/// <summary>
/// A named body profile (for example "My measurements", "Ada" (Spouse) or "Tobi" (Child)) reused across orders. Its
/// values live in immutable <see cref="MeasurementVersion"/>s: every edit adds a version, so an order can point at the
/// exact numbers the tailor cut from.
/// </summary>
public sealed class MeasurementSet
{
    public const int MaxNameLength = 60;
    public const int MaxSetsPerOwner = 15;
    public const string DefaultName = "My measurements";

    private readonly List<MeasurementVersion> _versions = [];

    private MeasurementSet() { }

    public string Id { get; private set; } = $"MST-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OwnerUserId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public MeasurementRelationship Relationship { get; private set; } = MeasurementRelationship.Self;

    /// <summary>Null for profiles saved before gender was asked for, until the customer adds it.</summary>
    public Gender? Gender { get; private set; }
    public int CurrentVersionNumber { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<MeasurementVersion> Versions => _versions;

    public MeasurementVersion Current => _versions.Single(v => v.Number == CurrentVersionNumber);

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MaxNameLength;

    public static string DefaultNameFor(MeasurementRelationship relationship) => relationship switch
    {
        MeasurementRelationship.Spouse => "My spouse",
        MeasurementRelationship.Child => "My child",
        MeasurementRelationship.Parent => "My parent",
        MeasurementRelationship.Other => "Family member",
        _ => DefaultName
    };

    /// <summary>A new set always starts with its first version, so a set is never empty.</summary>
    public static MeasurementSet Create(
        string ownerUserId,
        string name,
        MeasurementEntry first,
        DateTimeOffset now,
        MeasurementRelationship relationship = MeasurementRelationship.Self,
        Gender? gender = null)
    {
        if (!IsValidName(name)) throw new ArgumentException("Invalid set name.", nameof(name));

        var set = new MeasurementSet
        {
            OwnerUserId = ownerUserId,
            Name = name.Trim(),
            Relationship = relationship,
            Gender = gender,
            CreatedAtUtc = now
        };
        set.AddVersion(first, now);
        return set;
    }

    /// <summary>Updates the profile's display name, relationship and/or gender without touching version history or last-measured time.</summary>
    public void UpdateProfile(string? name, MeasurementRelationship? relationship, Gender? gender = null)
    {
        if (name is not null)
        {
            if (!IsValidName(name)) throw new ArgumentException("Invalid set name.", nameof(name));
            Name = name.Trim();
        }
        if (relationship is { } rel)
            Relationship = rel;
        if (gender is not null)
            Gender = gender;
    }

    /// <summary>Adds the next version and makes it current. Earlier versions never change.</summary>
    public MeasurementVersion AddVersion(MeasurementEntry entry, DateTimeOffset now)
    {
        var problem = entry.Values.Validate() ?? MeasurementEntry.ValidateNotes(entry.Notes);
        if (problem is not null) throw new ArgumentException(problem, nameof(entry));

        var version = MeasurementVersion.Create(Id, CurrentVersionNumber + 1, entry, now);
        _versions.Add(version);
        CurrentVersionNumber = version.Number;
        UpdatedAtUtc = now;
        return version;
    }
}

/// <summary>Who produced a version. Scan versions are always estimates until scans are checked against tape measurements (T32).</summary>
public enum MeasurementSource
{
    Manual,
    Scan,
    Tailor
}

/// <summary>What a new version is made from.</summary>
public sealed record MeasurementEntry(
    MeasurementSource Source,
    MeasurementValues Values,
    string? Notes,
    string CreatedByUserId,
    string? ScanId = null)
{
    public const int MaxNotesLength = 1000;

    public static string? ValidateNotes(string? notes) =>
        notes is { Length: > MaxNotesLength } ? $"notes are at most {MaxNotesLength} characters." : null;
}

/// <summary>One immutable snapshot of a set's measurements.</summary>
public sealed class MeasurementVersion
{
    private MeasurementVersion() { }

    public string Id { get; private set; } = $"MSV-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string MeasurementSetId { get; private set; } = string.Empty;
    public int Number { get; private set; }
    public MeasurementSource Source { get; private set; }
    public bool IsEstimate { get; private set; }
    public MeasurementValues Values { get; private set; } = MeasurementValues.Empty;
    public string? Notes { get; private set; }
    public string CreatedByUserId { get; private set; } = string.Empty;
    public string? ScanId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static MeasurementVersion Create(string setId, int number, MeasurementEntry entry, DateTimeOffset now) => new()
    {
        MeasurementSetId = setId,
        Number = number,
        Source = entry.Source,
        IsEstimate = entry.Source == MeasurementSource.Scan,
        Values = entry.Values.Rounded(),
        Notes = string.IsNullOrWhiteSpace(entry.Notes) ? null : entry.Notes.Trim(),
        CreatedByUserId = entry.CreatedByUserId,
        ScanId = entry.ScanId,
        CreatedAtUtc = now
    };
}
