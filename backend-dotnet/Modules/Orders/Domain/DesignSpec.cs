namespace TailorFit.Modules.Orders.Domain;

public sealed record DesignSpecAnswer(string QuestionId, string Question, string Value, string Answer);

/// <summary>
/// The design the customer chose from their fabric photo (T38), copied onto the order or custom request so later
/// changes to the idea change nothing. Images are private storage keys. Source is Catalogue or Concept; a concept is an
/// AI-generated picture that the tailor makes to quote, never a promise of the exact result.
/// </summary>
public sealed record DesignSpec(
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
    DateTimeOffset ChosenAtUtc)
{
    public const string CatalogueSource = "Catalogue";
    public const string ConceptSource = "Concept";

    public bool IsConcept => Source == ConceptSource;
}
