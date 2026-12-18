using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>Copies a chosen design idea onto orders and custom requests, and shows it back with short-lived image links.</summary>
public sealed class DesignSpecs(IDesignIdeas ideas, IObjectStorage storage)
{
    private const int LinkMinutes = 60;

    public const string NotChosen = "Choose a design in your design ideas first.";

    /// <summary>The customer's chosen design from <paramref name="ideaId"/> as a spec to store, or null when there isn't one.</summary>
    public async Task<DesignSpec?> FindChosenAsync(string customerUserId, string ideaId, CancellationToken ct)
    {
        var chosen = await ideas.FindChosenAsync(customerUserId, ideaId, ct);
        return chosen is null
            ? null
            : new DesignSpec(
                chosen.IdeaId, chosen.Source, chosen.Title, chosen.Category,
                chosen.Answers.Select(a => new Domain.DesignSpecAnswer(a.QuestionId, a.Question, a.Value, a.Answer)).ToList(),
                chosen.FabricColours, chosen.FabricPattern, chosen.FabricPhotoObjectKey, chosen.ImageObjectKey,
                chosen.CatalogueDesignId, chosen.ConceptPrompt, chosen.ChosenAtUtc);
    }

    public DesignSpecResponse? ToResponse(DesignSpec? spec) => spec is null
        ? null
        : new DesignSpecResponse(
            spec.IdeaId, spec.Source, spec.IsConcept, spec.Title, spec.Category,
            spec.Answers.Select(a => new DesignAnswerResponse(a.QuestionId, a.Question, a.Value, a.Answer)).ToList(),
            spec.FabricColours, spec.FabricPattern, Link(spec.FabricPhotoObjectKey), Link(spec.ImageObjectKey),
            spec.CatalogueDesignId, spec.ConceptPrompt, spec.ChosenAtUtc);

    /// <summary>The picture that stands for the spec on a card: the chosen design, else the fabric.</summary>
    public string? CoverUrl(DesignSpec? spec) => spec is null ? null : Link(spec.ImageObjectKey) ?? Link(spec.FabricPhotoObjectKey);

    private string? Link(string? objectKey) =>
        objectKey is not null && storage.IsConfigured ? storage.CreatePresignedGetUrl(objectKey, LinkMinutes) : null;
}
