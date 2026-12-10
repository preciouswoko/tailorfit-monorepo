using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Every Customer, Tailor and Rider accepts the current legal documents for their role at sign-up, and again
/// whenever an admin publishes a new version (T04a).
/// </summary>
[Collection(IntegrationCollection.Name)]
public class TermsTests(TailorFitApiFactory api)
{
    private const string Password = "Terms-Password-1";

    [Theory]
    [InlineData("Customer", new[] { "TermsOfUse", "PrivacyPolicy" })]
    [InlineData("Tailor", new[] { "TermsOfUse", "PrivacyPolicy", "TailorAgreement", "FabricLiability" })]
    [InlineData("Rider", new[] { "TermsOfUse", "PrivacyPolicy", "RiderAgreement", "FabricLiability" })]
    public async Task Anyone_can_read_the_documents_a_role_must_accept(string role, string[] kinds)
    {
        var documents = await api.CreateAnonymousClient()
            .GetFromJsonAsync<List<LegalDocumentResponse>>($"/api/legal/documents/current?role={role}");

        Assert.Equal(kinds, documents!.Select(d => d.Kind));
        Assert.All(documents!, d => Assert.False(string.IsNullOrWhiteSpace(d.Body)));
    }

    [Fact]
    public async Task Unknown_role_is_rejected_when_reading_documents()
    {
        var response = await api.CreateAnonymousClient().GetAsync("/api/legal/documents/current?role=Admin");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sign_up_is_refused_without_the_current_terms_for_the_role()
    {
        var client = api.CreateAnonymousClient();
        var customerTerms = await api.TermsForAsync("Customer");
        var tailorTerms = await api.TermsForAsync("Tailor");
        var riderTerms = await api.TermsForAsync("Rider");

        var none = await Register(client, "Customer", null);
        var stale = await Register(client, "Customer", customerTerms.Select(t => t with { Version = "old" }).ToList());
        var missingAgreement = await Register(client, "Tailor", customerTerms);
        var wrongRole = await Register(client, "Customer", riderTerms);
        var complete = await Register(client, "Tailor", tailorTerms);

        Assert.Equal(HttpStatusCode.BadRequest, none.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingAgreement.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongRole.StatusCode);
        Assert.Equal(HttpStatusCode.Created, complete.StatusCode);
    }

    [Fact]
    public async Task Sign_up_records_each_acceptance_with_time_address_and_device()
    {
        var client = api.CreateAnonymousClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TailorFitApp/1.0");
        var terms = await api.TermsForAsync("Rider");

        var response = await Register(client, "Rider", terms);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        var status = await client.GetFromJsonAsync<MyTermsStatusResponse>("/api/legal/me");

        Assert.True(status!.AllAccepted);
        Assert.Empty(status.Pending);
        Assert.Equal(terms.Select(t => t.Kind).Order(), status.Accepted.Select(a => a.Kind).Order());

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var current = await api.CreateAnonymousClient()
            .GetFromJsonAsync<List<LegalDocumentResponse>>("/api/legal/documents/current?role=Rider");
        var riderAgreement = current!.Single(d => d.Kind == "RiderAgreement");
        var records = await admin.Http.GetFromJsonAsync<PagedResponse<TermsAcceptanceRecordResponse>>(
            $"/api/admin/legal/documents/{riderAgreement.Id}/acceptances?pageSize=50");
        var mine = records!.Items.Single(r => r.UserId == auth.UserId);
        Assert.Equal("TailorFitApp/1.0", mine.UserAgent);
        Assert.Equal(auth.Email, mine.Email);
        Assert.Equal("Rider", mine.Role);
    }

    [Fact]
    public async Task A_new_version_blocks_affected_users_until_they_accept_it()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.GetAsync("/api/users/me")).StatusCode);

        var version = $"v-{Guid.NewGuid():N}"[..20];
        var publish = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents", new PublishLegalDocumentRequest(
            "RiderAgreement", version, "TailorFit Rider Agreement", "# Rider Agreement\n\nNew terms.", "Guarantor rules added."));
        Assert.Equal(HttpStatusCode.Created, publish.StatusCode);

        // Customers don't accept the Rider Agreement, so nothing changes for them.
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.GetAsync("/api/users/me")).StatusCode);

        var blocked = await rider.Http.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.PreconditionRequired, blocked.StatusCode);
        var body = (await blocked.Content.ReadFromJsonAsync<TermsRequiredResponse>())!;
        Assert.Equal(TermsRequiredResponse.ErrorCode, body.Code);
        Assert.Equal([new TermsReference("RiderAgreement", version)], body.Pending);

        // Signing out and reading or accepting terms still work while blocked; admins are never blocked.
        var status = await rider.Http.GetFromJsonAsync<MyTermsStatusResponse>("/api/legal/me");
        Assert.False(status!.AllAccepted);
        Assert.Equal("Guarantor rules added.", status.Pending.Single().ChangeSummary);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.GetAsync("/api/admin/stats")).StatusCode);

        var accept = await rider.Http.PostAsJsonAsync("/api/legal/me/accept",
            new AcceptTermsRequest([new TermsReference("RiderAgreement", version)]));
        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        Assert.True((await accept.Content.ReadFromJsonAsync<MyTermsStatusResponse>())!.AllAccepted);
        Assert.Equal(HttpStatusCode.OK, (await rider.Http.GetAsync("/api/users/me")).StatusCode);

        // New riders sign up against the new version.
        Assert.Contains(new TermsReference("RiderAgreement", version), await api.TermsForAsync("Rider"));
    }

    [Fact]
    public async Task Accepting_rejects_stale_versions_and_documents_for_other_roles()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var stale = await customer.Http.PostAsJsonAsync("/api/legal/me/accept",
            new AcceptTermsRequest([new TermsReference("TermsOfUse", "not-current")]));
        var otherRole = await customer.Http.PostAsJsonAsync("/api/legal/me/accept",
            new AcceptTermsRequest((await api.TermsForAsync("Tailor")).Where(t => t.Kind == "TailorAgreement").ToList()));
        var again = await customer.Http.PostAsJsonAsync("/api/legal/me/accept",
            new AcceptTermsRequest(await api.TermsForAsync("Customer")));

        Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherRole.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
    }

    [Fact]
    public async Task Publishing_checks_the_kind_fields_and_version()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var version = $"dup-{Guid.NewGuid():N}"[..20];

        var unknownKind = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents",
            new PublishLegalDocumentRequest("CookiePolicy", version, "Cookies", "Body", null));
        var noBody = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents",
            new PublishLegalDocumentRequest("TailorAgreement", version, "Tailor Agreement", " ", null));
        var first = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents",
            new PublishLegalDocumentRequest("TailorAgreement", version, "Tailor Agreement", "Body", null));
        var duplicate = await admin.Http.PostAsJsonAsync("/api/admin/legal/documents",
            new PublishLegalDocumentRequest("TailorAgreement", version, "Tailor Agreement", "Body", null));
        var history = await admin.Http.GetFromJsonAsync<PagedResponse<LegalDocumentResponse>>(
            "/api/admin/legal/documents?kind=TailorAgreement");

        Assert.Equal(HttpStatusCode.BadRequest, unknownKind.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noBody.StatusCode);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(version, history!.Items.First().Version);
        Assert.Contains(history.Items, d => d.IsPlaceholder);
    }

    private static Task<HttpResponseMessage> Register(HttpClient client, string role, IReadOnlyList<TermsReference>? terms) =>
        client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            $"terms-{Guid.NewGuid():N}@integration.test", Password, "Terms Tester", role, null, terms));
}
