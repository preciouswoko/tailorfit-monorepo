using TailorFit.Modules.DesignIdeas.Domain;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T38: design idea questions, option order, the concept job and the fallback to catalogue matches.</summary>
public class DesignIdeaTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly GarmentType Gown = DesignQuestions.FindGarment("gown")!;

    private static DesignIdea Started()
    {
        var (idea, problem) = DesignIdea.Start("CUS-1", "image/jpeg", Now);
        Assert.Null(problem);
        return idea!;
    }

    private static IReadOnlyList<CatalogueChoice> Catalogue(int count) =>
        Enumerable.Range(1, count)
            .Select(i => new CatalogueChoice($"DSN-{i}", "TLR-1", "Atelier", $"Gown {i}", 50_000_00, "NGN", 10, $"designs/DSN-{i}/p.jpg"))
            .ToList();

    [Fact]
    public void Questions_are_at_most_five_and_answers_must_be_known_options()
    {
        Assert.Equal(5, DesignQuestions.All.Count);
        Assert.Equal(DesignQuestions.MaxQuestions, DesignQuestions.All.Count);

        var (answers, problem) = DesignQuestions.Validate(new Dictionary<string, string?> { ["SLEEVE"] = "long", ["occasion"] = "Wedding", ["fit"] = "" });
        Assert.Null(problem);
        Assert.Equal(["occasion", "sleeve"], answers!.Select(a => a.QuestionId));
        Assert.Equal("Long sleeves", answers[1].Answer);

        Assert.NotNull(DesignQuestions.Validate(new Dictionary<string, string?> { ["colour"] = "Red" }).Problem);
        Assert.NotNull(DesignQuestions.Validate(new Dictionary<string, string?> { ["sleeve"] = "Puffy" }).Problem);
        Assert.Empty(DesignQuestions.Validate(null).Answers!);
    }

    [Fact]
    public void Answers_give_catalogue_keywords_and_prompt_phrases()
    {
        var (answers, _) = DesignQuestions.Validate(new Dictionary<string, string?> { ["occasion"] = "Owambe", ["length"] = "Long" });
        Assert.Contains("aso ebi", DesignQuestions.KeywordsFor(answers!));
        Assert.Equal(["for an owambe party", "ankle or floor length"], DesignQuestions.PromptPhrasesFor(answers!));
    }

    [Fact]
    public void Only_photo_types_are_accepted_and_the_photo_lives_under_the_idea()
    {
        Assert.NotNull(DesignIdea.Start("CUS-1", "application/pdf", Now).Problem);
        var idea = Started();
        Assert.Equal($"design-ideas/{idea.Id}/fabric.jpg", idea.FabricObjectKey);
        Assert.Equal(DesignIdeaStatus.AwaitingPhoto, idea.Status);
    }

    [Fact]
    public void The_retention_sweep_deletes_the_fabric_photo_and_every_requested_concept_slot_but_never_catalogue_covers()
    {
        var idea = Started();
        idea.Submit(Gown, [], Catalogue(4), Now);
        idea.StartJob(2, Now);

        var keys = idea.OwnedObjectKeys();

        Assert.Equal(
            [$"design-ideas/{idea.Id}/fabric.jpg", $"design-ideas/{idea.Id}/concepts/1.jpg", $"design-ideas/{idea.Id}/concepts/2.jpg"],
            keys);
        Assert.DoesNotContain(keys, k => k.StartsWith("designs/", StringComparison.Ordinal));
    }

    [Fact]
    public void Catalogue_options_come_first_and_concepts_follow_by_slot()
    {
        var idea = Started();
        Assert.Null(idea.Submit(Gown, [], Catalogue(9), Now));
        Assert.Equal(DesignIdea.MaxCatalogueOptions, idea.Options.Count);

        idea.StartJob(3, Now);
        Assert.Null(idea.CompleteJob(["#112233"], "solid", [new ConceptImage(2, "b"), new ConceptImage(1, "a")], "FLUX.1-schnell", null, Now));

        Assert.Equal(DesignIdeaJobStatus.Completed, idea.JobStatus);
        Assert.Equal("Solid", idea.FabricPattern);
        var kinds = idea.Options.Select(o => o.Kind).ToList();
        Assert.Equal(DesignIdea.MaxCatalogueOptions, kinds.TakeWhile(k => k == DesignOptionKind.Catalogue).Count());
        Assert.Equal([1, 2], idea.Options.Where(o => o.IsConcept).Select(o => o.Position));
        Assert.All(idea.Options.Where(o => o.IsConcept), o => Assert.Equal("Gown concept", o.Title));
        Assert.Equal($"design-ideas/{idea.Id}/concepts/1.jpg", idea.Options.First(o => o.IsConcept).ImageObjectKey);
    }

    [Fact]
    public void The_worker_answer_is_recorded_once_and_checked()
    {
        var idea = Started();
        idea.Submit(Gown, [], Catalogue(4), Now);
        idea.StartJob(2, Now);

        Assert.NotNull(idea.CompleteJob(["red"], null, [], null, null, Now));
        Assert.NotNull(idea.CompleteJob([], null, [new ConceptImage(3, null)], null, null, Now));
        Assert.NotNull(idea.CompleteJob([], "Tartan", [], null, null, Now));
        Assert.Null(idea.CompleteJob([], null, [], null, "FLUX unavailable", Now));
        Assert.NotNull(idea.CompleteJob([], null, [], null, null, Now));
        Assert.Equal(4, idea.Options.Count);
    }

    [Fact]
    public void A_silent_job_counts_as_failed_after_the_timeout_and_catalogue_options_stay()
    {
        var idea = Started();
        idea.Submit(Gown, [], Catalogue(4), Now);
        idea.StartJob(4, Now);

        Assert.Equal(DesignIdeaJobStatus.Pending, idea.EffectiveJobStatus(Now + TimeSpan.FromMinutes(5)));
        Assert.Equal(DesignIdeaJobStatus.Failed, idea.EffectiveJobStatus(Now + DesignIdea.JobTimeout + TimeSpan.FromSeconds(1)));
        Assert.Equal(4, idea.Options.Count);
    }

    [Fact]
    public void Submitting_twice_or_choosing_early_or_an_unknown_option_is_refused()
    {
        var idea = Started();
        Assert.NotNull(idea.Choose("DIO-X", Now));
        Assert.Null(idea.Submit(Gown, [], Catalogue(4), Now));
        Assert.NotNull(idea.Submit(Gown, [], Catalogue(4), Now));
        Assert.NotNull(idea.Choose("DIO-X", Now));

        var option = idea.Options[2];
        Assert.Null(idea.Choose(option.Id, Now));
        Assert.Equal(DesignIdeaStatus.Chosen, idea.Status);
        Assert.Same(option, idea.ChosenOption);
    }

    [Fact]
    public void Keyword_hits_ignore_case_and_count_each_keyword_once()
    {
        Assert.Equal(2, DesignKeywords.Hits("Fitted WEDDING gown for a wedding", ["wedding", "fitted", "owambe"]));
        Assert.Equal(0, DesignKeywords.Hits(null, ["wedding"]));
    }

    [Fact]
    public void A_custom_request_from_a_design_idea_can_publish_without_photos_and_takes_its_category()
    {
        var spec = new DesignSpec("DID-1", DesignSpec.ConceptSource, "Gown concept", "Gown", [], ["#4A1424"], "Solid",
            "design-ideas/DID-1/fabric.jpg", "design-ideas/DID-1/concepts/1.jpg", null, "prompt", Now);
        var (request, problem) = CustomRequest.Create(
            "CUS-1", "Gown from my fabric", "Please make the concept from my design ideas.", null, true, null, 6.45, 3.39, "Lagos", "NG", Now, spec);
        Assert.Null(problem);
        Assert.Equal("Gown", request!.Category);
        Assert.True(request.HasPictures);
        Assert.Null(request.Publish(
            [CustomRequestMatch.Create(request.Id, "TLR-1", "USR-T1", "House of Aso", "Lagos", 4.8, 12, 30, 2.1, 88.0)], Now));
    }
}
