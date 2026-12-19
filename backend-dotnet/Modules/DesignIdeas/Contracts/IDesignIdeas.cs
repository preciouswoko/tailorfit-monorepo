namespace TailorFit.Modules.DesignIdeas.Contracts;

/// <summary>What orders and custom requests may ask of design ideas (T38).</summary>
public interface IDesignIdeas
{
    /// <summary>
    /// The customer's chosen design as a spec to copy, or null when the idea isn't theirs, nothing is chosen or it has
    /// expired. The idea is marked as used, so its fabric photo and concept image are kept (T41 retention).
    /// </summary>
    Task<ChosenDesignSpec?> FindChosenAsync(string customerUserId, string ideaId, CancellationToken ct = default);
}

public static class DesignSpecSources
{
    public const string Catalogue = "Catalogue";
    public const string Concept = "Concept";
}

public record DesignSpecAnswer(string QuestionId, string Question, string Value, string Answer);

/// <summary>
/// A snapshot of the chosen design. Object keys point at private storage; whoever shows it signs short-lived links.
/// <see cref="CatalogueDesignId"/> is set when <see cref="Source"/> is Catalogue; <see cref="ConceptPrompt"/> when Concept.
/// </summary>
public record ChosenDesignSpec(
    string IdeaId,
    string Source,
    string Title,
    string Category,
    IReadOnlyList<DesignSpecAnswer> Answers,
    IReadOnlyList<string> FabricColours,
    string? FabricPattern,
    string FabricPhotoObjectKey,
    string? ImageObjectKey,
    string? CatalogueDesignId,
    string? ConceptPrompt,
    DateTimeOffset ChosenAtUtc);
