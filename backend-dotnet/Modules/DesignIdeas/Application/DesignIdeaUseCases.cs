using System.Text.Json;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.Modules.DesignIdeas.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.DesignIdeas.Application;

internal static class DesignIdeaMessages
{
    public const string ChangedConcurrently = "These design ideas changed meanwhile. Reload and try again.";
}

/// <summary>A customer starts: they get a link to upload their fabric photo and the questions to ask next.</summary>
public sealed class StartDesignIdea(IDesignIdeaRepository ideas, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<StartDesignIdeaResponse>> HandleAsync(string customerUserId, StartDesignIdeaRequest request, CancellationToken ct = default)
    {
        if (!storage.IsConfigured) return Error.Unavailable("Photo storage is not available right now. Please try again later.");
        var (idea, problem) = DesignIdea.Start(customerUserId, request.ContentType, clock.GetUtcNow());
        if (idea is null) return Error.Validation(problem!);

        ideas.Add(idea);
        if (!await ideas.TrySaveChangesAsync(ct)) return Error.Conflict(DesignIdeaMessages.ChangedConcurrently);
        return new StartDesignIdeaResponse(
            idea.Id, storage.CreatePresignedPutUrl(idea.FabricObjectKey, idea.FabricContentType), DesignIdeaMapper.Questionnaire);
    }
}

/// <summary>
/// The customer says what garment they want and answers the questions. Catalogue matches are listed at once, topped
/// up with best sellers so there are at least <see cref="DesignIdea.MinimumOptions"/> when the catalogue allows. Then
/// the worker is asked to analyse the fabric and, when concept images are switched on, to draw them. If the worker is
/// off or unreachable the catalogue options stand alone.
/// </summary>
public sealed class SubmitDesignIdea(
    IDesignIdeaRepository ideas,
    IDesignSuggestions catalogue,
    IDesignIdeaWorker worker,
    IObjectStorage storage,
    DesignIdeaMapper mapper,
    TimeProvider clock)
{
    /// <summary>How long the worker's photo and upload links last: past the job timeout, so a slow GPU start still finishes.</summary>
    private const int WorkerLinkMinutes = 20;

    public async Task<Result<DesignIdeaResponse>> HandleAsync(
        string customerUserId, string ideaId, SubmitDesignIdeaRequest request, CancellationToken ct = default)
    {
        var garment = DesignQuestions.FindGarment(request.Category);
        if (garment is null)
            return Error.Validation($"category must be one of {string.Join(", ", DesignQuestions.Garments.Select(g => g.Value))}.");
        var (answers, problem) = DesignQuestions.Validate(request.Answers);
        if (answers is null) return Error.Validation(problem!);

        var idea = await ideas.FindOwnedAsync(ideaId, customerUserId, ct);
        if (idea is null) return Error.NotFound();
        if (idea.Status != DesignIdeaStatus.AwaitingPhoto)
            return Error.Conflict("These design ideas were already submitted. Start again to change your answers.");
        if (!await storage.ExistsAsync(idea.FabricObjectKey, ct))
            return Error.Validation("Upload your fabric photo first.");

        var now = clock.GetUtcNow();
        var choices = await SuggestAsync(garment, answers, ct);
        var submitProblem = idea.Submit(garment, answers, choices, now);
        if (submitProblem is not null) return Error.Conflict(submitProblem);

        var concepts = worker.IsConfigured ? worker.ConceptsPerIdea : 0;
        if (worker.IsConfigured) idea.StartJob(concepts, now);
        if (!await ideas.TrySaveChangesAsync(ct)) return Error.Conflict(DesignIdeaMessages.ChangedConcurrently);

        if (worker.IsConfigured)
            await DispatchAsync(idea, garment, answers, ct);
        return mapper.ToResponse(idea);
    }

    private async Task<IReadOnlyList<CatalogueChoice>> SuggestAsync(GarmentType garment, IReadOnlyList<DesignAnswer> answers, CancellationToken ct)
    {
        var keywords = DesignQuestions.KeywordsFor(answers);
        var category = garment.Value == "Other" ? null : garment.Value;
        var found = (await catalogue.SuggestAsync(new DesignSuggestionQuery(category, keywords, DesignIdea.MaxCatalogueOptions), ct)).ToList();

        // Too few in that garment: fill up with the best matches from the rest of the catalogue.
        if (found.Count < DesignIdea.MinimumOptions && category is not null)
        {
            var more = await catalogue.SuggestAsync(
                new DesignSuggestionQuery(null, keywords, DesignIdea.MinimumOptions - found.Count, found.Select(f => f.DesignId).ToList()), ct);
            found.AddRange(more);
        }

        return found.Select(s => new CatalogueChoice(
            s.DesignId, s.TailorId, s.TailorBusinessName, s.Title, s.PriceMinor, s.Currency, s.TurnaroundDays, s.CoverPhotoObjectKey)).ToList();
    }

    private async Task DispatchAsync(DesignIdea idea, GarmentType garment, IReadOnlyList<DesignAnswer> answers, CancellationToken ct)
    {
        var uploads = Enumerable.Range(1, idea.ConceptsRequested)
            .Select(slot => new ConceptUpload(slot, storage.CreatePresignedPutUrl(idea.ConceptObjectKey(slot), "image/jpeg", WorkerLinkMinutes)))
            .ToList();
        var failedStatus = await worker.DispatchAsync(new DesignIdeaWorkRequest(
            idea.Id,
            storage.CreatePresignedGetUrl(idea.FabricObjectKey, WorkerLinkMinutes),
            garment.PromptPhrase,
            DesignQuestions.PromptPhrasesFor(answers),
            uploads), ct);
        if (failedStatus is null) return;

        // The row version protects a job a fast callback already finished: then this save is refused and the callback wins.
        idea.FailJob($"Worker dispatch returned {failedStatus}.", clock.GetUtcNow());
        await ideas.TrySaveChangesAsync(ct);
    }
}

public sealed class GetDesignIdea(IDesignIdeaRepository ideas, DesignIdeaMapper mapper)
{
    public async Task<Result<DesignIdeaResponse>> HandleAsync(string customerUserId, string ideaId, CancellationToken ct = default)
    {
        var idea = await ideas.FindOwnedAsync(ideaId, customerUserId, ct);
        return idea is null ? Error.NotFound() : mapper.ToResponse(idea);
    }
}

/// <summary>The customer picks one option; it becomes the design spec their order or custom request copies.</summary>
public sealed class ChooseDesignOption(IDesignIdeaRepository ideas, DesignIdeaMapper mapper, TimeProvider clock)
{
    public async Task<Result<DesignIdeaResponse>> HandleAsync(
        string customerUserId, string ideaId, ChooseDesignOptionRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.OptionId)) return Error.Validation("optionId is required.");
        var idea = await ideas.FindOwnedAsync(ideaId, customerUserId, ct);
        if (idea is null) return Error.NotFound();
        if (idea.Status == DesignIdeaStatus.AwaitingPhoto) return Error.Conflict("Answer the questions first to see your design options.");
        if (!idea.HasOption(request.OptionId.Trim())) return Error.Validation("optionId isn't one of these design options.");

        var problem = idea.Choose(request.OptionId.Trim(), clock.GetUtcNow());
        if (problem is not null) return Error.Conflict(problem);
        if (!await ideas.TrySaveChangesAsync(ct)) return Error.Conflict(DesignIdeaMessages.ChangedConcurrently);
        return mapper.ToResponse(idea);
    }
}

/// <summary>
/// The worker's signed callback: verify (fail closed, 5-minute replay window), match the URL id to the body id, and
/// record the fabric analysis and the concept images once. A concept counts only when its file is really in storage.
/// </summary>
public sealed class CompleteDesignIdeaJob(
    IDesignIdeaRepository ideas, IDesignIdeaCallbackVerifier verifier, IObjectStorage storage, TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<Result<DesignIdeaJobRecordedResponse>> HandleAsync(
        string ideaId, string rawBody, string? timestamp, string? signature, CancellationToken ct = default)
    {
        if (!verifier.IsConfigured) return Error.Unavailable("Webhook verification secret is not configured (fail-closed).");
        if (!verifier.Verify(timestamp, signature, rawBody)) return Error.Unauthorized("Invalid or expired HMAC signature.");

        DesignIdeaJobCallback? payload;
        try
        {
            payload = JsonSerializer.Deserialize<DesignIdeaJobCallback>(rawBody, JsonOptions);
        }
        catch (JsonException)
        {
            return Error.Validation("Invalid JSON payload.");
        }
        if (payload is null) return Error.Validation("Invalid JSON payload.");
        if (!string.Equals(payload.IdeaId, ideaId, StringComparison.Ordinal))
            return Error.Validation("URL ideaId does not match body ideaId.");
        if (payload.Status is not ("Completed" or "Failed"))
            return Error.Validation("status must be Completed or Failed.");

        var idea = await ideas.FindAsync(ideaId, ct);
        if (idea is null) return Error.NotFound();
        if (idea.JobStatus != DesignIdeaJobStatus.Pending) return Error.Conflict("This job has already finished (replay rejected).");

        var now = clock.GetUtcNow();
        if (payload.Status == "Failed")
        {
            idea.FailJob(payload.ErrorMessage ?? "Design idea processing failed.", now);
        }
        else
        {
            var concepts = new List<ConceptImage>();
            if (payload.Concepts?.Any(c => c is null) == true) return Error.Validation("concepts must not contain null entries.");
            if (payload.FabricColours?.Any(c => c is null) == true) return Error.Validation("fabricColours must not contain null entries.");
            foreach (var concept in payload.Concepts ?? [])
            {
                if (concept.Slot < 1 || concept.Slot > idea.ConceptsRequested) return Error.Validation("A concept image is in a slot that wasn't asked for.");
                if (await storage.ExistsAsync(idea.ConceptObjectKey(concept.Slot), ct))
                    concepts.Add(new ConceptImage(concept.Slot, concept.Prompt));
            }

            var problem = idea.CompleteJob(payload.FabricColours, payload.FabricPattern, concepts, payload.Model, payload.ErrorMessage, now);
            if (problem is not null) return Error.Validation(problem);
        }

        if (!await ideas.TrySaveChangesAsync(ct)) return Error.Conflict("This job has already finished (replay rejected).");
        return new DesignIdeaJobRecordedResponse(
            idea.Id, DesignIdeaMapper.ConceptStatus(idea, now), idea.Options.Count(o => o.IsConcept));
    }
}

/// <summary>
/// Lets orders and custom requests copy a customer's chosen design. Copying marks the idea as used, so the retention
/// sweep keeps its pictures for the order or request that shows them.
/// </summary>
public sealed class DesignIdeaLookup(IDesignIdeaRepository ideas, TimeProvider clock) : IDesignIdeas
{
    public async Task<ChosenDesignSpec?> FindChosenAsync(string customerUserId, string ideaId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ideaId)) return null;
        var idea = await ideas.FindOwnedAsync(ideaId.Trim(), customerUserId, ct);
        var spec = idea is null ? null : DesignIdeaMapper.ToSpec(idea);
        if (spec is null) return null;
        return await ideas.TryMarkUsedAsync(idea!.Id, clock.GetUtcNow(), ct) ? spec : null;
    }
}
