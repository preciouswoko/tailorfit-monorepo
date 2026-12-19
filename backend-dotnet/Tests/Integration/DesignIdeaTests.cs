using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.Modules.DesignIdeas.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T38: fabric photo and questions in; catalogue matches first, FLUX concepts when switched on; the choice saved on orders and custom requests.</summary>
[Collection(IntegrationCollection.Name)]
public class DesignIdeaTests(TailorFitApiFactory api)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<string, string?> WeddingAnswers = new()
    {
        ["occasion"] = "Wedding",
        ["fit"] = "Fitted",
        ["sleeve"] = "Long",
        ["lining"] = "Lined"
    };

    [Fact]
    public async Task Without_the_worker_catalogue_matches_are_offered_and_the_chosen_design_is_saved_on_the_order()
    {
        var (tailor, matching) = await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var idea = await SubmitAsync(customer, "Bridal", WeddingAnswers);

        Assert.Equal("Ready", idea.Status);
        Assert.Equal("NotRequested", idea.ConceptStatus);
        Assert.True(idea.Options.Count >= 4, $"Expected at least 4 options, got {idea.Options.Count}.");
        Assert.All(idea.Options, o => Assert.Equal("Catalogue", o.Kind));
        Assert.Contains(idea.Options, o => o.DesignId == matching.DesignId);
        Assert.Equal(["occasion", "fit", "sleeve", "lining"], idea.Answers.Select(a => a.QuestionId));
        Assert.Equal("Wedding", idea.Answers[0].Answer);
        Assert.Empty(api.DesignIdeaWorker.Requests.Where(r => r.IdeaId == idea.IdeaId));

        var option = idea.Options.Single(o => o.DesignId == matching.DesignId);
        var chosen = await ChooseAsync(customer, idea.IdeaId, option.OptionId);
        Assert.Equal("Chosen", chosen.Status);
        Assert.NotNull(chosen.Spec);
        Assert.Equal(("Catalogue", false, matching.DesignId), (chosen.Spec!.Source, chosen.Spec.IsConcept, chosen.Spec.CatalogueDesignId));

        var other = idea.Options.First(o => o.DesignId != matching.DesignId);
        var mismatched = await customer.Http.PostAsJsonAsync("/api/orders", OrderFor(other.DesignId!, await MeasurementVersionAsync(customer), idea.IdeaId));
        Assert.Equal(HttpStatusCode.BadRequest, mismatched.StatusCode);

        var placed = await customer.Http.PostAsJsonAsync("/api/orders", OrderFor(matching.DesignId, await MeasurementVersionAsync(customer), idea.IdeaId));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var order = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
        Assert.NotNull(order.DesignSpec);
        Assert.Equal(idea.IdeaId, order.DesignSpec!.IdeaId);
        Assert.Equal("Bridal", order.DesignSpec.Category);
        Assert.Contains(order.DesignSpec.Answers, a => a.QuestionId == "sleeve" && a.Answer == "Long sleeves");

        var tailorView = await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{order.OrderId}");
        Assert.Equal(idea.IdeaId, tailorView!.DesignSpec?.IdeaId);
    }

    [Fact]
    public async Task Concept_images_are_added_after_catalogue_matches_and_a_concept_leads_into_a_custom_request()
    {
        await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        api.DesignIdeaWorker.IsConfigured = true;
        api.DesignIdeaWorker.ConceptsPerIdea = 2;
        try
        {
            var idea = await SubmitAsync(customer, "Bridal", WeddingAnswers);
            Assert.Equal("Pending", idea.ConceptStatus);
            Assert.Equal(2, idea.ConceptsRequested);

            var sent = Assert.Single(api.DesignIdeaWorker.Requests, r => r.IdeaId == idea.IdeaId);
            Assert.Equal(2, sent.ConceptUploads.Count);
            Assert.Contains("for a wedding", sent.Details);
            Assert.DoesNotContain(customer.UserId, JsonSerializer.Serialize(sent));

            // The worker uploads only the first image, then reports both slots: only the uploaded one counts.
            api.Storage.CompleteUpload(sent.ConceptUploads[0].UploadUrl);
            var callback = new DesignIdeaJobCallback(
                idea.IdeaId, "Completed", ["#4a1424", "#D9BC82"], "Patterned",
                [new DesignIdeaConceptCallback(1, "A bridal gown in oxblood and gold"), new DesignIdeaConceptCallback(2, "Second")],
                "FLUX.1-schnell", null);

            var badSignature = await PostCallbackAsync(idea.IdeaId, callback, signature: "0000");
            Assert.Equal(HttpStatusCode.Unauthorized, badSignature.StatusCode);
            var wrongId = await PostCallbackAsync("DID-NOTTHISONE00", callback);
            Assert.Equal(HttpStatusCode.BadRequest, wrongId.StatusCode);
            var nullColour = await PostCallbackAsync(idea.IdeaId, callback with { FabricColours = [null!] });
            Assert.Equal(HttpStatusCode.BadRequest, nullColour.StatusCode);
            var nullConcept = await PostCallbackAsync(idea.IdeaId, callback with { Concepts = [null!] });
            Assert.Equal(HttpStatusCode.BadRequest, nullConcept.StatusCode);

            var recorded = await PostCallbackAsync(idea.IdeaId, callback);
            Assert.True(recorded.StatusCode == HttpStatusCode.OK, await recorded.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict, (await PostCallbackAsync(idea.IdeaId, callback)).StatusCode);

            var ready = (await customer.Http.GetFromJsonAsync<DesignIdeaResponse>($"/api/design-ideas/{idea.IdeaId}"))!;
            Assert.Equal("Completed", ready.ConceptStatus);
            Assert.Equal(["#4A1424", "#D9BC82"], ready.Fabric!.Colours);
            var concept = Assert.Single(ready.Options, o => o.IsConcept);
            Assert.Equal("Concept", concept.Kind);
            Assert.Equal("Bridal concept", concept.Title);
            Assert.Equal(ready.Options.Count - 1, ready.Options.ToList().IndexOf(concept));
            Assert.True(ready.Options.Count >= 4);

            var chosen = await ChooseAsync(customer, idea.IdeaId, concept.OptionId);
            Assert.True(chosen.Spec!.IsConcept);
            Assert.Equal("A bridal gown in oxblood and gold", chosen.Spec.ConceptPrompt);

            // A concept is made through a custom request: it needs no extra photos and goes to matched tailors (T30, T31).
            var created = await customer.Http.PostAsJsonAsync("/api/custom-requests", new CreateCustomRequestRequest(
                "Wedding gown from my fabric", "Bridal concept from my design ideas, please quote.", null, HasMaterial: true,
                NeededBy: null, Latitude: 6.5, Longitude: 3.3, City: "Lagos", CountryCode: "NG", DesignIdeaId: idea.IdeaId));
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
            var request = (await created.Content.ReadFromJsonAsync<CustomRequestDetailResponse>())!;
            Assert.Equal("Bridal", request.Category);
            Assert.True(request.DesignSpec!.IsConcept);
            Assert.NotNull(request.DesignSpec.ImageUrl);

            var published = await customer.Http.PostAsync($"/api/custom-requests/{request.RequestId}/publish", null);
            Assert.True(published.StatusCode == HttpStatusCode.OK, await published.Content.ReadAsStringAsync());

            var conceptOrder = await customer.Http.PostAsJsonAsync("/api/orders",
                OrderFor(ready.Options.First(o => !o.IsConcept).DesignId!, await MeasurementVersionAsync(customer), idea.IdeaId));
            Assert.Equal(HttpStatusCode.BadRequest, conceptOrder.StatusCode);
        }
        finally
        {
            api.DesignIdeaWorker.Reset();
        }
    }

    [Fact]
    public async Task When_the_worker_is_unreachable_the_catalogue_options_stand_alone()
    {
        await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        api.DesignIdeaWorker.IsConfigured = true;
        api.DesignIdeaWorker.ConceptsPerIdea = 4;
        api.DesignIdeaWorker.FailWith = 503;
        try
        {
            var idea = await SubmitAsync(customer, "Bridal", WeddingAnswers);
            Assert.Equal("Failed", idea.ConceptStatus);
            Assert.True(idea.Options.Count >= 4);
            Assert.DoesNotContain(idea.Options, o => o.IsConcept);
        }
        finally
        {
            api.DesignIdeaWorker.Reset();
        }
    }

    [Fact]
    public async Task Answers_are_checked_the_photo_must_be_uploaded_and_ideas_are_private()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var questions = (await customer.Http.GetFromJsonAsync<DesignQuestionnaireResponse>("/api/design-ideas/questions"))!;
        Assert.Equal(5, questions.MaxQuestions);
        Assert.Equal(["occasion", "fit", "length", "sleeve", "lining"], questions.Questions.Select(q => q.Id));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.Http.PostAsJsonAsync("/api/design-ideas", new StartDesignIdeaRequest("application/pdf"))).StatusCode);

        var started = await StartAsync(customer);
        var early = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{started.IdeaId}/submit", new SubmitDesignIdeaRequest("Gown", null));
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("fabric photo", await early.Content.ReadAsStringAsync());

        api.Storage.CompleteUpload(started.UploadUrl);
        var unknownQuestion = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{started.IdeaId}/submit",
            new SubmitDesignIdeaRequest("Gown", new Dictionary<string, string?> { ["colour"] = "Red" }));
        Assert.Equal(HttpStatusCode.BadRequest, unknownQuestion.StatusCode);
        var badAnswer = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{started.IdeaId}/submit",
            new SubmitDesignIdeaRequest("Gown", new Dictionary<string, string?> { ["sleeve"] = "Puffy" }));
        Assert.Equal(HttpStatusCode.BadRequest, badAnswer.StatusCode);
        var badGarment = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{started.IdeaId}/submit",
            new SubmitDesignIdeaRequest("Spacesuit", null));
        Assert.Equal(HttpStatusCode.BadRequest, badGarment.StatusCode);

        var stranger = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.GetAsync($"/api/design-ideas/{started.IdeaId}")).StatusCode);

        var noChoice = await customer.Http.PostAsJsonAsync("/api/custom-requests", new CreateCustomRequestRequest(
            "Gown", "A gown from my fabric please.", "Gown", true, null, 6.5, 3.3, "Lagos", "NG", started.IdeaId));
        Assert.Equal(HttpStatusCode.BadRequest, noChoice.StatusCode);
    }

    [Fact]
    public async Task Designs_of_a_blacklisted_tailor_are_no_longer_suggested_or_orderable()
    {
        var (tailor, matching) = await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var before = await SubmitAsync(customer, "Bridal", WeddingAnswers);
        Assert.Contains(before.Options, o => o.DesignId == matching.DesignId);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var tailorEmail = (await tailor.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;
        var blacklisted = await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Email", tailorEmail, "Took a customer's fabric and stopped answering", "Ticket 4127"));
        Assert.True(blacklisted.IsSuccessStatusCode, await blacklisted.Content.ReadAsStringAsync());

        var after = await SubmitAsync(customer, "Bridal", WeddingAnswers);

        Assert.DoesNotContain(after.Options, o => o.TailorId == matching.TailorId);
        var order = await customer.Http.PostAsJsonAsync("/api/orders",
            OrderFor(matching.DesignId, await MeasurementVersionAsync(customer), null));
        Assert.Equal(HttpStatusCode.BadRequest, order.StatusCode);
    }

    [Fact]
    public async Task Unused_ideas_and_their_photos_are_deleted_after_the_retention_period_but_ideas_on_orders_are_kept()
    {
        var (_, matching) = await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var unused = await SubmitAsync(customer, "Bridal", WeddingAnswers);
        var used = await SubmitAsync(customer, "Bridal", WeddingAnswers);
        await ChooseAsync(customer, used.IdeaId, used.Options.Single(o => o.DesignId == matching.DesignId).OptionId);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", OrderFor(matching.DesignId, await MeasurementVersionAsync(customer), used.IdeaId));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());

        using (var scope = api.Services.CreateScope())
        {
            var sweep = scope.ServiceProvider.GetRequiredService<DesignIdeaRetentionSweep>();
            await sweep.RunAsync(DateTimeOffset.UtcNow.AddDays(DesignIdea.DefaultRetentionDays + 1));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.GetAsync($"/api/design-ideas/{unused.IdeaId}")).StatusCode);
        Assert.Contains($"design-ideas/{unused.IdeaId}/fabric.jpg", api.Storage.DeletedKeys);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.GetAsync($"/api/design-ideas/{used.IdeaId}")).StatusCode);
        Assert.DoesNotContain($"design-ideas/{used.IdeaId}/fabric.jpg", api.Storage.DeletedKeys);
    }

    [Fact]
    public async Task Ideas_younger_than_the_retention_period_are_kept()
    {
        await BridalCatalogueAsync();
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var idea = await SubmitAsync(customer, "Bridal", WeddingAnswers);

        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DesignIdeaRetentionSweep>().RunAsync(DateTimeOffset.UtcNow.AddDays(DesignIdea.DefaultRetentionDays - 1));

        Assert.Equal(HttpStatusCode.OK, (await customer.Http.GetAsync($"/api/design-ideas/{idea.IdeaId}")).StatusCode);
        Assert.DoesNotContain($"design-ideas/{idea.IdeaId}/fabric.jpg", api.Storage.DeletedKeys);
    }

    private static PlaceOrderRequest OrderFor(string designId, string versionId, string? ideaId) => new(
        designId, versionId,
        new OrderAddressDto("5 Bourdillon Road", "Ikoyi", "Lagos", "NG", null, "+2348012345678", null, 6.45, 3.43),
        null, null, "SelfPickup", AcceptCancellationTerms: true, DesignIdeaId: ideaId);

    private async Task<StartDesignIdeaResponse> StartAsync(TestUserClient customer)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/design-ideas", new StartDesignIdeaRequest("image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StartDesignIdeaResponse>())!;
    }

    private async Task<DesignIdeaResponse> SubmitAsync(TestUserClient customer, string category, Dictionary<string, string?> answers)
    {
        var started = await StartAsync(customer);
        api.Storage.CompleteUpload(started.UploadUrl);
        var response = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{started.IdeaId}/submit", new SubmitDesignIdeaRequest(category, answers));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DesignIdeaResponse>())!;
    }

    private static async Task<DesignIdeaResponse> ChooseAsync(TestUserClient customer, string ideaId, string optionId)
    {
        var response = await customer.Http.PostAsJsonAsync($"/api/design-ideas/{ideaId}/choose", new ChooseDesignOptionRequest(optionId));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DesignIdeaResponse>())!;
    }

    private Task<HttpResponseMessage> PostCallbackAsync(string ideaId, DesignIdeaJobCallback callback, string? signature = null)
    {
        var body = JsonSerializer.Serialize(callback, JsonOptions);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/design-ideas/{ideaId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", signature ?? HmacVerifier.ComputeSignature(timestamp, body, TailorFitApiFactory.WebhookSecret));
        return api.CreateAnonymousClient().SendAsync(request);
    }

    /// <summary>A verified tailor with four published Bridal designs; the one returned mentions a fitted, lined wedding gown.</summary>
    private async Task<(TestUserClient Tailor, DesignResponse Matching)> BridalCatalogueAsync()
    {
        var (tailor, _) = await PublishedDesignAsync(api, 40_000_00);
        DesignResponse? matching = null;
        foreach (var (title, description) in new[]
        {
            ("Fitted wedding gown", "Lined lace with long sleeve detail for your wedding."),
            ("Reception dress", "Light and simple."),
            ("Traditional bridal set", "Iro and buba."),
            ("Bridal cape", "Sheer cape.")
        })
        {
            var created = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", new SaveDesignRequest(title, description, "Bridal", 90_000_00, 14, true));
            var design = (await created.Content.ReadFromJsonAsync<DesignResponse>())!;
            var photo = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/jpeg"));
            api.Storage.CompleteUpload((await photo.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.UploadUrl);
            var published = await tailor.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/publish", null);
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
            matching ??= design;
        }
        return (tailor, matching!);
    }
}
