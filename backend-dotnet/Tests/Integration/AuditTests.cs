using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T08: every privileged decision writes one append-only audit entry in the same request, and only admins can read
/// the log. Tests filter by the id they created because the database is shared across the collection.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class AuditTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Verifying_a_tailor_writes_one_entry_with_the_admin_and_tailor_ids()
    {
        var tailor = await PendingTailorAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var verify = await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var entries = await EntriesAsync($"action={AuditActions.TailorVerified}&subjectId={tailor.Id}");

        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var entry = Assert.Single(entries.Items);
        Assert.Equal(admin.UserId, entry.ActorUserId);
        Assert.Equal(AuditSubjectTypes.Tailor, entry.SubjectType);
        Assert.Equal(tailor.Id, entry.SubjectId);
        Assert.False(string.IsNullOrWhiteSpace(entry.Details));
    }

    [Fact]
    public async Task A_rejection_keeps_the_reason_and_a_failed_change_writes_nothing()
    {
        var tailor = await PendingTailorAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var reject = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{tailor.Id}/reject", new RejectTailorRequest("ID photo is blurred"));
        var verifyRejected = await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var rejectAgain = await admin.Http.PostAsJsonAsync(
            $"/api/admin/tailors/{tailor.Id}/reject", new RejectTailorRequest("again"));
        var rejected = await EntriesAsync($"action={AuditActions.TailorRejected}&subjectId={tailor.Id}");
        var verified = await EntriesAsync($"action={AuditActions.TailorVerified}&subjectId={tailor.Id}");

        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, verifyRejected.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, rejectAgain.StatusCode);
        Assert.Contains("ID photo is blurred", Assert.Single(rejected.Items).Details);
        Assert.Empty(verified.Items);
    }

    [Fact]
    public async Task Pricing_and_legal_decisions_are_audited()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        var create = await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules", new CreatePricingRuleRequest(
            "Tailor", tailor.UserId, 1500, null, null, null, "Founding tailor rate"));
        var rule = (await create.Content.ReadFromJsonAsync<PricingRuleResponse>())!;
        var retire = await admin.Http.PostAsJsonAsync(
            $"/api/admin/pricing/rules/{rule.RuleId}/retire", new RetirePricingRuleRequest("Rate ended"));
        var version = $"audit-{Guid.NewGuid():N}"[..20];
        var publish = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents", new PublishLegalDocumentRequest(
            "PrivacyPolicy", version, "Privacy Policy", "Body", null));
        var document = (await publish.Content.ReadFromJsonAsync<LegalDocumentResponse>())!;

        var created = await EntriesAsync($"action={AuditActions.PricingRuleCreated}&subjectId={rule.RuleId}");
        var retired = await EntriesAsync($"action={AuditActions.PricingRuleRetired}&subjectId={rule.RuleId}");
        var published = await EntriesAsync($"action={AuditActions.LegalDocumentPublished}&subjectId={document.Id}");

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        Assert.Equal(HttpStatusCode.Created, publish.StatusCode);
        Assert.Contains("commissionBps=1500", Assert.Single(created.Items).Details);
        Assert.Contains("Rate ended", Assert.Single(retired.Items).Details);
        Assert.Contains(version, Assert.Single(published.Items).Details);
        Assert.All(created.Items.Concat(retired.Items).Concat(published.Items), e => Assert.Equal(admin.UserId, e.ActorUserId));
    }

    [Fact]
    public async Task A_broadcast_audits_the_role_and_title_but_never_the_body()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var title = $"Audit broadcast {Guid.NewGuid():N}";
        var secretBody = $"body-marker-{Guid.NewGuid():N}";

        var broadcast = await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast", new BroadcastNotificationRequest(TestRoles.Rider, title, secretBody));
        var entries = await EntriesAsync($"action={AuditActions.NotificationBroadcast}&subjectId={TestRoles.Rider}");
        var entry = Assert.Single(entries.Items, e => e.Details.Contains(title));
        var all = await EntriesAsync("pageSize=50");

        Assert.Equal(HttpStatusCode.OK, broadcast.StatusCode);
        Assert.Equal(AuditSubjectTypes.User, entry.SubjectType);
        Assert.Contains($"role={TestRoles.Rider}", entry.Details);
        Assert.DoesNotContain(all.Items, e => e.Details.Contains(secretBody));
    }

    [Fact]
    public async Task A_broadcast_needs_a_known_role_a_title_and_a_body()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast", new BroadcastNotificationRequest("Everyone", "Title", "Body"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast", new BroadcastNotificationRequest(TestRoles.Rider, " ", "Body"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast", new BroadcastNotificationRequest(TestRoles.Rider, "Title", new string('x', 1001)))).StatusCode);

        var sent = await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast", new BroadcastNotificationRequest("rider", " Weekend dispatch ", "Body", SendEmail: true));
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        var result = (await sent.Content.ReadFromJsonAsync<BroadcastResult>())!;
        Assert.Equal((TestRoles.Rider, "Weekend dispatch", true), (result.TargetRole, result.Title, result.SendEmail));
    }

    [Fact]
    public async Task The_log_filters_and_pages_newest_first()
    {
        var first = await PendingTailorAsync();
        var second = await PendingTailorAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await admin.Http.PostAsync($"/api/admin/tailors/{first.Id}/verify", null);
        await admin.Http.PostAsync($"/api/admin/tailors/{second.Id}/verify", null);

        var both = await EntriesAsync($"action={AuditActions.TailorVerified}&actorUserId={admin.UserId}&pageSize=50");
        var page = await EntriesAsync($"action={AuditActions.TailorVerified}&actorUserId={admin.UserId}&page=1&pageSize=1");
        var badType = await admin.Http.GetAsync("/api/admin/audit?subjectType=Spaceship");

        Assert.Contains(both.Items, e => e.SubjectId == first.Id);
        Assert.Contains(both.Items, e => e.SubjectId == second.Id);
        Assert.True(both.Items.Zip(both.Items.Skip(1)).All(pair => pair.First.CreatedAtUtc >= pair.Second.CreatedAtUtc));
        Assert.Single(page.Items);
        Assert.True(page.Total >= 2);
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
    }

    [Fact]
    public async Task The_log_cannot_be_edited_or_deleted()
    {
        var tailor = await PendingTailorAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await admin.Http.PostAsync($"/api/admin/tailors/{tailor.Id}/verify", null);
        var entry = (await EntriesAsync($"subjectId={tailor.Id}")).Items.First();

        var update = await admin.Http.PutAsJsonAsync($"/api/admin/audit/{entry.Id}", new { details = "rewritten" });
        var delete = await admin.Http.DeleteAsync($"/api/admin/audit/{entry.Id}");
        var recreate = await admin.Http.PostAsJsonAsync("/api/admin/audit", new { action = "tailor.verified" });

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, recreate.StatusCode);
    }

    [Fact]
    public async Task Guarantor_decisions_are_audited()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var verified = await AddGuarantorAsync(rider.Http);
        var rejected = await AddGuarantorAsync(rider.Http);

        var verify = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{verified.Id}/verify",
            new VerifyGuarantorRequest(true, true, true, null));
        var reject = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{rejected.Id}/reject",
            new RejectGuarantorRequest("Phone number did not answer.", "Tried three times."));

        var verifiedEntries = await EntriesAsync($"action={AuditActions.GuarantorVerified}&subjectId={verified.Id}");
        var rejectedEntries = await EntriesAsync($"action={AuditActions.GuarantorRejected}&subjectId={rejected.Id}");

        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        var entry = Assert.Single(verifiedEntries.Items);
        Assert.Equal(AuditSubjectTypes.Guarantor, entry.SubjectType);
        Assert.Equal(admin.UserId, entry.ActorUserId);
        Assert.Contains("reason: Phone number did not answer.", Assert.Single(rejectedEntries.Items).Details);
    }

    [Fact]
    public async Task Blacklist_decisions_are_audited_without_recording_the_value()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var value = $"+234{Random.Shared.NextInt64(7_000_000_000, 9_999_999_999)}";

        var add = await admin.Http.PostAsJsonAsync(
            "/api/admin/compliance/blacklist", new CreateBlacklistEntryRequest("Phone", value, "Chargeback fraud", null));
        var entry = (await add.Content.ReadFromJsonAsync<BlacklistEntryResponse>())!;
        var remove = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/blacklist/{entry.Id}/remove", new RemoveBlacklistEntryRequest("Cleared after review."));
        var added = await EntriesAsync($"action={AuditActions.BlacklistAdded}&subjectId={entry.Id}");
        var removed = await EntriesAsync($"action={AuditActions.BlacklistRemoved}&subjectId={entry.Id}");
        var allAdded = await EntriesAsync($"action={AuditActions.BlacklistAdded}&pageSize=50");

        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        Assert.Equal(HttpStatusCode.OK, remove.StatusCode);
        var addEntry = Assert.Single(added.Items);
        Assert.Equal(AuditSubjectTypes.Blacklist, addEntry.SubjectType);
        Assert.Contains("Phone", addEntry.Details);
        Assert.Equal(AuditSubjectTypes.Blacklist, Assert.Single(removed.Items).SubjectType);
        Assert.DoesNotContain(allAdded.Items, e => e.Details.Contains(value));
    }

    private sealed record PendingTailor(TestUserClient Client, string Id);

    private async Task<PendingTailor> PendingTailorAsync()
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var city = $"City{Guid.NewGuid():N}"[..20];
        var save = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            "Audit Atelier",
            "Bespoke.",
            new TailorAddressDto("1 Audit Street", city, "Lagos", "NG", null),
            6.45,
            3.39,
            "Standard",
            7));
        save.EnsureSuccessStatusCode();
        await AddKycAsync(tailor, "GovernmentId");
        await AddKycAsync(tailor, "Portfolio");
        var submit = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);
        var profile = (await save.Content.ReadFromJsonAsync<TailorProfileResponse>())!;
        return new PendingTailor(tailor, profile.TailorId);
    }

    private async Task AddKycAsync(TestUserClient tailor, string type)
    {
        var response = await tailor.Http.PostAsJsonAsync(
            "/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = (await response.Content.ReadFromJsonAsync<KycUploadResponse>())!;
        // Every reserved document needs a finished upload before the profile can be submitted.
        api.Storage.CompleteUpload(upload.UploadUrl);
    }

    private static GuarantorRequest Guarantor() => new(
        "Audit Guarantor",
        $"+234{Random.Shared.NextInt64(7_000_000_000, 9_999_999_999)}",
        null,
        "1 Audit Street, Lagos",
        "Civil servant",
        "Uncle",
        "NIN",
        $"{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}");

    private static async Task<GuarantorResponse> AddGuarantorAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GuarantorResponse>())!;
    }

    private async Task<PagedResponse<AuditEntryResponse>> EntriesAsync(string query)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>($"/api/admin/audit?{query}"))!;
    }
}
