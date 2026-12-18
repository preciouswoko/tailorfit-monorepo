namespace TailorFit.Modules.DesignIdeas.Contracts;

public record StartDesignIdeaRequest(string? ContentType);

public record DesignQuestionOptionResponse(string Value, string Label);

public record DesignQuestionResponse(string Id, string Prompt, IReadOnlyList<DesignQuestionOptionResponse> Options);

/// <summary>The garment choices and the follow-up questions, so the app renders them without hard-coding.</summary>
public record DesignQuestionnaireResponse(
    IReadOnlyList<DesignQuestionOptionResponse> Garments, IReadOnlyList<DesignQuestionResponse> Questions, int MaxQuestions);

public record StartDesignIdeaResponse(string IdeaId, string UploadUrl, DesignQuestionnaireResponse Questionnaire);

/// <summary>The garment wanted and answers keyed by question id (occasion, fit, length, sleeve, lining); unanswered questions are left out.</summary>
public record SubmitDesignIdeaRequest(string? Category, IReadOnlyDictionary<string, string?>? Answers);

public record ChooseDesignOptionRequest(string? OptionId);

public record DesignAnswerResponse(string QuestionId, string Question, string Value, string Answer);

public record FabricAnalysisResponse(IReadOnlyList<string> Colours, string? Pattern);

/// <summary>
/// A design option. Catalogue options can be ordered as they are; concept options (<see cref="IsConcept"/>) are
/// AI-generated pictures labelled as concepts, which a tailor quotes to make through a custom request.
/// </summary>
public record DesignOptionResponse(
    string OptionId,
    string Kind,
    bool IsConcept,
    string Title,
    string? ImageUrl,
    string? DesignId,
    string? TailorId,
    string? TailorBusinessName,
    long? PriceMinor,
    string? Currency,
    int? TurnaroundDays);

/// <summary>
/// conceptStatus: NotRequested (concept images are off), Pending (still drawing: poll again), Completed or Failed.
/// Catalogue options are listed whatever the concept status.
/// </summary>
public record DesignIdeaResponse(
    string IdeaId,
    string Status,
    string? Category,
    string? FabricPhotoUrl,
    IReadOnlyList<DesignAnswerResponse> Answers,
    FabricAnalysisResponse? Fabric,
    string ConceptStatus,
    int ConceptsRequested,
    IReadOnlyList<DesignOptionResponse> Options,
    string? ChosenOptionId,
    DesignSpecResponse? Spec,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary>
/// The chosen design as a structured spec: garment, answers, fabric analysis and the chosen picture. Orders and custom
/// requests keep a copy, so the tailor sees exactly what the customer picked.
/// </summary>
public record DesignSpecResponse(
    string IdeaId,
    string Source,
    bool IsConcept,
    string Title,
    string Category,
    IReadOnlyList<DesignAnswerResponse> Answers,
    IReadOnlyList<string> FabricColours,
    string? FabricPattern,
    string? FabricPhotoUrl,
    string? ImageUrl,
    string? CatalogueDesignId,
    string? ConceptPrompt,
    DateTimeOffset ChosenAtUtc);

/// <summary>The worker's signed callback body.</summary>
public record DesignIdeaJobCallback(
    string? IdeaId,
    string? Status,
    IReadOnlyList<string>? FabricColours,
    string? FabricPattern,
    IReadOnlyList<DesignIdeaConceptCallback>? Concepts,
    string? Model,
    string? ErrorMessage);

public record DesignIdeaConceptCallback(int Slot, string? Prompt);

public record DesignIdeaJobRecordedResponse(string IdeaId, string ConceptStatus, int Concepts);
