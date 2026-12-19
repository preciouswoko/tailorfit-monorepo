using System.Text.RegularExpressions;

namespace TailorFit.Modules.DesignIdeas.Domain;

/// <summary>AwaitingPhoto: the fabric photo is being uploaded. Ready: options are listed. Chosen: the customer picked one (they may still change it).</summary>
public enum DesignIdeaStatus
{
    AwaitingPhoto,
    Ready,
    Chosen
}

/// <summary>The worker job that analyses the fabric photo and, when switched on, draws concept images.</summary>
public enum DesignIdeaJobStatus
{
    NotRequested,
    Pending,
    Completed,
    Failed
}

public enum DesignOptionKind
{
    /// <summary>A real design from a verified tailor's catalogue that can be ordered as it is.</summary>
    Catalogue,

    /// <summary>An AI-generated concept image (FLUX.1 [schnell]). Always labelled as a concept; a tailor quotes to make it.</summary>
    Concept
}

/// <summary>A catalogue design offered as an option, copied when the idea was submitted.</summary>
public sealed record CatalogueChoice(
    string DesignId, string TailorId, string TailorBusinessName, string Title, long PriceMinor, string Currency, int TurnaroundDays,
    string? CoverPhotoObjectKey);

/// <summary>A concept image the worker uploaded to its slot.</summary>
public sealed record ConceptImage(int Slot, string? Prompt);

/// <summary>
/// A customer's "fabric photo to design ideas" session (T38). They photograph their fabric, say what garment they want
/// and answer up to five questions. Catalogue matches are listed straight away; a worker then analyses the fabric's
/// colours and, when concept images are switched on, adds AI concept options. Catalogue options always come first and
/// stay when generation is off or fails. The chosen option becomes a design spec that orders and custom requests copy.
/// </summary>
public sealed partial class DesignIdea
{
    public const int MaxCatalogueOptions = 6;
    public const int MinimumOptions = 4;
    public const int MaxConcepts = 4;
    public const int MaxFabricColours = 5;
    public const int MaxPromptLength = 600;
    public const int MaxErrorLength = 300;

    /// <summary>
    /// How long an idea that no order or custom request used is kept (NDPA data minimisation, T41). Its fabric photo and
    /// concept images are then deleted with it. Configurable with DESIGN_IDEA_RETENTION_DAYS.
    /// </summary>
    public const int DefaultRetentionDays = 30;

    /// <summary>After this long without the worker's answer the job counts as failed and the catalogue options stand alone.</summary>
    public static readonly TimeSpan JobTimeout = TimeSpan.FromMinutes(10);

    public static readonly IReadOnlyList<string> FabricPatterns = ["Solid", "Patterned"];

    public static readonly IReadOnlyDictionary<string, string> AllowedPhotoContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp"
    };

    private readonly List<DesignIdeaOption> _options = [];
    private List<DesignAnswer> _answers = [];
    private List<string> _fabricColours = [];

    private DesignIdea() { }

    public string Id { get; private set; } = NewId("DID");
    public string CustomerUserId { get; private set; } = string.Empty;
    public string FabricObjectKey { get; private set; } = string.Empty;
    public string FabricContentType { get; private set; } = string.Empty;
    public string? Category { get; private set; }
    public DesignIdeaStatus Status { get; private set; }

    public DesignIdeaJobStatus JobStatus { get; private set; }
    public int ConceptsRequested { get; private set; }
    public DateTimeOffset? JobStartedAtUtc { get; private set; }
    public DateTimeOffset? JobFinishedAtUtc { get; private set; }
    public string? JobError { get; private set; }

    /// <summary>The generator that drew the concepts, such as "FLUX.1-schnell".</summary>
    public string? ConceptModel { get; private set; }

    /// <summary>Main colours of the fabric as #RRGGBB, most dominant first; empty until analysed.</summary>
    public IReadOnlyList<string> FabricColours
    {
        get => _fabricColours;
        private set => _fabricColours = [.. value];
    }

    /// <summary>Solid or Patterned, once analysed.</summary>
    public string? FabricPattern { get; private set; }

    public IReadOnlyList<DesignAnswer> Answers
    {
        get => _answers;
        private set => _answers = [.. value];
    }

    public string? ChosenOptionId { get; private set; }
    public DateTimeOffset? ChosenAtUtc { get; private set; }

    /// <summary>When an order or custom request first copied this idea's design: its pictures are then kept with that record.</summary>
    public DateTimeOffset? UsedAtUtc { get; private set; }

    /// <summary>When the retention sweep started deleting this unused idea (T41): it is gone to the customer from then on.</summary>
    public DateTimeOffset? ExpiredAtUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Catalogue options first (by rank), then concepts (by slot).</summary>
    public IReadOnlyList<DesignIdeaOption> Options =>
        _options.OrderBy(o => o.Kind == DesignOptionKind.Catalogue ? 0 : 1).ThenBy(o => o.Position).ToList();

    public DesignIdeaOption? ChosenOption => ChosenOptionId is null ? null : _options.FirstOrDefault(o => o.Id == ChosenOptionId);

    public static (DesignIdea? Idea, string? Problem) Start(string customerUserId, string? contentType, DateTimeOffset now)
    {
        var cleanType = contentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedPhotoContentTypes.TryGetValue(cleanType, out var ext))
            return (null, $"contentType must be one of {string.Join(", ", AllowedPhotoContentTypes.Keys)}.");

        var idea = new DesignIdea
        {
            CustomerUserId = customerUserId,
            FabricContentType = cleanType,
            Status = DesignIdeaStatus.AwaitingPhoto,
            JobStatus = DesignIdeaJobStatus.NotRequested,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        idea.FabricObjectKey = $"design-ideas/{idea.Id}/fabric.{ext}";
        return (idea, null);
    }

    /// <summary>Where the worker uploads concept image <paramref name="slot"/> (1-based).</summary>
    public string ConceptObjectKey(int slot) => $"design-ideas/{Id}/concepts/{slot}.jpg";

    /// <summary>Records the garment and answers and lists the catalogue matches. Done once, after the photo is uploaded.</summary>
    public string? Submit(GarmentType garment, IReadOnlyList<DesignAnswer> answers, IReadOnlyList<CatalogueChoice> catalogue, DateTimeOffset now)
    {
        if (Status != DesignIdeaStatus.AwaitingPhoto) return "These design ideas were already submitted. Start again to change your answers.";
        if (answers.Count > DesignQuestions.MaxQuestions) return $"Answer at most {DesignQuestions.MaxQuestions} questions.";

        Category = garment.Value;
        Answers = answers;
        var position = 0;
        foreach (var choice in catalogue.DistinctBy(c => c.DesignId).Take(MaxCatalogueOptions))
            _options.Add(DesignIdeaOption.ForCatalogue(Id, ++position, choice));
        Status = DesignIdeaStatus.Ready;
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>The worker was asked to analyse the photo and draw <paramref name="concepts"/> concept images (0 for analysis only).</summary>
    public void StartJob(int concepts, DateTimeOffset now)
    {
        ConceptsRequested = Math.Clamp(concepts, 0, MaxConcepts);
        JobStatus = DesignIdeaJobStatus.Pending;
        JobStartedAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>The worker could not be reached: catalogue options stand alone.</summary>
    public void FailJob(string error, DateTimeOffset now)
    {
        JobStatus = DesignIdeaJobStatus.Failed;
        JobError = Truncate(error, MaxErrorLength);
        JobFinishedAtUtc = now;
        UpdatedAtUtc = now;
    }

    /// <summary>The job's status as the customer sees it: a job silent for longer than <see cref="JobTimeout"/> has failed.</summary>
    public DesignIdeaJobStatus EffectiveJobStatus(DateTimeOffset now) =>
        JobStatus == DesignIdeaJobStatus.Pending && JobStartedAtUtc is { } started && now - started > JobTimeout
            ? DesignIdeaJobStatus.Failed
            : JobStatus;

    /// <summary>
    /// Records the worker's answer once: the fabric analysis and the concept images it uploaded. Colours must be
    /// #RRGGBB and slots must be ones that were asked for.
    /// </summary>
    public string? CompleteJob(
        IReadOnlyList<string>? colours, string? pattern, IReadOnlyList<ConceptImage> concepts, string? model, string? error, DateTimeOffset now)
    {
        if (JobStatus != DesignIdeaJobStatus.Pending) return "This job has already finished.";

        if ((colours ?? []).Any(c => c is null)) return "Fabric colours must be #RRGGBB.";
        var cleanColours = (colours ?? []).Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        if (cleanColours.Count > MaxFabricColours) return $"At most {MaxFabricColours} fabric colours.";
        if (cleanColours.Any(c => !HexColour().IsMatch(c))) return "Fabric colours must be #RRGGBB.";
        var cleanPattern = string.IsNullOrWhiteSpace(pattern)
            ? null
            : FabricPatterns.FirstOrDefault(p => string.Equals(p, pattern.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(pattern) && cleanPattern is null) return $"pattern must be one of {string.Join(", ", FabricPatterns)}.";
        if (concepts.Any(c => c.Slot < 1 || c.Slot > ConceptsRequested)) return "A concept image is in a slot that wasn't asked for.";

        FabricColours = cleanColours;
        FabricPattern = cleanPattern;
        foreach (var concept in concepts.DistinctBy(c => c.Slot).OrderBy(c => c.Slot))
            _options.Add(DesignIdeaOption.ForConcept(Id, concept.Slot, ConceptTitle(), ConceptObjectKey(concept.Slot), Truncate(concept.Prompt, MaxPromptLength)));

        ConceptModel = concepts.Count > 0 ? Truncate(model, 64) : null;
        JobError = Truncate(error, MaxErrorLength);
        JobStatus = DesignIdeaJobStatus.Completed;
        JobFinishedAtUtc = now;
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>The customer picks an option. They can change their mind; orders and requests copy the choice when made.</summary>
    public string? Choose(string optionId, DateTimeOffset now)
    {
        if (Status == DesignIdeaStatus.AwaitingPhoto) return "Answer the questions first to see your design options.";
        var option = _options.FirstOrDefault(o => string.Equals(o.Id, optionId, StringComparison.Ordinal));
        if (option is null) return $"Option {optionId} isn't one of these design ideas.";

        ChosenOptionId = option.Id;
        ChosenAtUtc = now;
        Status = DesignIdeaStatus.Chosen;
        UpdatedAtUtc = now;
        return null;
    }

    public bool HasOption(string optionId) => _options.Any(o => o.Id == optionId);

    /// <summary>
    /// The private files this idea owns: the fabric photo and its concept images. Catalogue cover photos belong to the
    /// tailor's design and are never included.
    /// </summary>
    public IReadOnlyList<string> OwnedObjectKeys() =>
        [FabricObjectKey, .. Enumerable.Range(1, Math.Max(ConceptsRequested, 0)).Select(ConceptObjectKey)];

    private string ConceptTitle()
    {
        var garment = DesignQuestions.FindGarment(Category)?.Label ?? "Outfit";
        return $"{garment} concept";
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];

    internal static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex HexColour();
}

/// <summary>One design option: a catalogue design (with its copied card details) or a concept image.</summary>
public sealed class DesignIdeaOption
{
    private DesignIdeaOption() { }

    public string Id { get; private set; } = DesignIdea.NewId("DIO");
    public string DesignIdeaId { get; private set; } = string.Empty;
    public DesignOptionKind Kind { get; private set; }

    /// <summary>Catalogue rank (1 is the best match) or concept slot.</summary>
    public int Position { get; private set; }

    public string Title { get; private set; } = string.Empty;
    public string? ImageObjectKey { get; private set; }

    public string? DesignId { get; private set; }
    public string? TailorId { get; private set; }
    public string? TailorBusinessName { get; private set; }
    public long? PriceMinor { get; private set; }
    public string? Currency { get; private set; }
    public int? TurnaroundDays { get; private set; }

    /// <summary>The text the concept image was drawn from, so the tailor sees what was asked for.</summary>
    public string? Prompt { get; private set; }

    public bool IsConcept => Kind == DesignOptionKind.Concept;

    internal static DesignIdeaOption ForCatalogue(string ideaId, int position, CatalogueChoice c) => new()
    {
        DesignIdeaId = ideaId,
        Kind = DesignOptionKind.Catalogue,
        Position = position,
        Title = c.Title,
        ImageObjectKey = c.CoverPhotoObjectKey,
        DesignId = c.DesignId,
        TailorId = c.TailorId,
        TailorBusinessName = c.TailorBusinessName,
        PriceMinor = c.PriceMinor,
        Currency = c.Currency,
        TurnaroundDays = c.TurnaroundDays
    };

    internal static DesignIdeaOption ForConcept(string ideaId, int slot, string title, string objectKey, string? prompt) => new()
    {
        DesignIdeaId = ideaId,
        Kind = DesignOptionKind.Concept,
        Position = slot,
        Title = title,
        ImageObjectKey = objectKey,
        Prompt = prompt
    };
}
