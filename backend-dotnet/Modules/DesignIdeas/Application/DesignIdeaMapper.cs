using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.Modules.DesignIdeas.Domain;

namespace TailorFit.Modules.DesignIdeas.Application;

/// <summary>Builds design idea responses. Image links are pre-signed GET URLs that expire.</summary>
public sealed class DesignIdeaMapper(IObjectStorage storage, TimeProvider clock)
{
    private const int LinkMinutes = 60;

    public static DesignQuestionnaireResponse Questionnaire { get; } = new(
        DesignQuestions.Garments.Select(g => new DesignQuestionOptionResponse(g.Value, g.Label)).ToList(),
        DesignQuestions.All.Select(q => new DesignQuestionResponse(
            q.Id, q.Prompt, q.Options.Select(o => new DesignQuestionOptionResponse(o.Value, o.Label)).ToList())).ToList(),
        DesignQuestions.MaxQuestions);

    public DesignIdeaResponse ToResponse(DesignIdea idea)
    {
        var now = clock.GetUtcNow();
        var analysed = idea.FabricColours.Count > 0 || idea.FabricPattern is not null;
        var spec = ToSpec(idea);
        return new DesignIdeaResponse(
            idea.Id,
            idea.Status.ToString(),
            idea.Category,
            idea.Status == DesignIdeaStatus.AwaitingPhoto ? null : Link(idea.FabricObjectKey),
            idea.Answers.Select(ToResponse).ToList(),
            analysed ? new FabricAnalysisResponse(idea.FabricColours, idea.FabricPattern) : null,
            ConceptStatus(idea, now),
            idea.ConceptsRequested,
            idea.Options.Select(ToResponse).ToList(),
            idea.ChosenOptionId,
            spec is null ? null : ToResponse(spec),
            idea.CreatedAtUtc,
            idea.UpdatedAtUtc);
    }

    /// <summary>Concept status as the app shows it: NotRequested when only the fabric was analysed (concepts are off).</summary>
    public static string ConceptStatus(DesignIdea idea, DateTimeOffset now) =>
        idea.ConceptsRequested == 0 ? nameof(DesignIdeaJobStatus.NotRequested) : idea.EffectiveJobStatus(now).ToString();

    public DesignSpecResponse ToResponse(ChosenDesignSpec spec) => new(
        spec.IdeaId,
        spec.Source,
        spec.Source == DesignSpecSources.Concept,
        spec.Title,
        spec.Category,
        spec.Answers.Select(a => new DesignAnswerResponse(a.QuestionId, a.Question, a.Value, a.Answer)).ToList(),
        spec.FabricColours,
        spec.FabricPattern,
        Link(spec.FabricPhotoObjectKey),
        Link(spec.ImageObjectKey),
        spec.CatalogueDesignId,
        spec.ConceptPrompt,
        spec.ChosenAtUtc);

    /// <summary>The chosen option as a spec to copy, or null when nothing is chosen.</summary>
    public static ChosenDesignSpec? ToSpec(DesignIdea idea)
    {
        var option = idea.ChosenOption;
        if (option is null || idea.Category is null || idea.ChosenAtUtc is null) return null;
        return new ChosenDesignSpec(
            idea.Id,
            option.IsConcept ? DesignSpecSources.Concept : DesignSpecSources.Catalogue,
            option.Title,
            idea.Category,
            idea.Answers.Select(a => new DesignSpecAnswer(a.QuestionId, a.Question, a.Value, a.Answer)).ToList(),
            idea.FabricColours,
            idea.FabricPattern,
            idea.FabricObjectKey,
            option.ImageObjectKey,
            option.DesignId,
            option.Prompt,
            idea.ChosenAtUtc.Value);
    }

    private DesignOptionResponse ToResponse(DesignIdeaOption o) => new(
        o.Id, o.Kind.ToString(), o.IsConcept, o.Title, Link(o.ImageObjectKey), o.DesignId, o.TailorId, o.TailorBusinessName,
        o.PriceMinor, o.Currency, o.TurnaroundDays);

    private static DesignAnswerResponse ToResponse(DesignAnswer a) => new(a.QuestionId, a.Question, a.Value, a.Answer);

    private string? Link(string? objectKey) =>
        objectKey is not null && storage.IsConfigured ? storage.CreatePresignedGetUrl(objectKey, LinkMinutes) : null;
}
