using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Admin.Contracts;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Admin overview counters come from the owning modules and move with real registrations and tickets.</summary>
[Collection(IntegrationCollection.Name)]
public class AdminStatsTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Admin_stats_reflect_new_users_and_an_open_ticket()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var before = await admin.Http.GetFromJsonAsync<AdminStatsResponse>("/api/admin/stats");

        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await api.CreateClientAsync(TestRoles.Tailor);
        await api.CreateClientAsync(TestRoles.Rider);

        var ticket = await customer.Http.PostAsJsonAsync(
            "/api/support/tickets",
            new CreateTicketRequest(null, $"Stats check {Guid.NewGuid():N}", "Please help."));
        Assert.Equal(HttpStatusCode.Created, ticket.StatusCode);

        var after = await admin.Http.GetFromJsonAsync<AdminStatsResponse>("/api/admin/stats");

        Assert.NotNull(before);
        Assert.NotNull(after);
        Assert.Equal(before.UsersByRole.Customer + 1, after.UsersByRole.Customer);
        Assert.Equal(before.UsersByRole.Tailor + 1, after.UsersByRole.Tailor);
        Assert.Equal(before.UsersByRole.Rider + 1, after.UsersByRole.Rider);
        Assert.Equal(before.UsersByRole.Admin, after.UsersByRole.Admin);
        Assert.Equal(before.OpenTickets + 1, after.OpenTickets);
        Assert.Equal(before.PendingKyc, after.PendingKyc);
    }

    [Fact]
    public async Task Admin_stats_count_tailors_waiting_for_kyc()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var before = await admin.Http.GetFromJsonAsync<AdminStatsResponse>("/api/admin/stats");

        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var save = await tailor.Http.PutAsJsonAsync("/api/tailors/me", Details());
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        await AddKycAsync(tailor, "GovernmentId");
        await AddKycAsync(tailor, "Portfolio");
        var submit = await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null);
        Assert.Equal(HttpStatusCode.OK, submit.StatusCode);

        var after = await admin.Http.GetFromJsonAsync<AdminStatsResponse>("/api/admin/stats");

        Assert.NotNull(before);
        Assert.NotNull(after);
        Assert.Equal(before.PendingKyc + 1, after.PendingKyc);
    }

    [Fact]
    public async Task Non_admins_cannot_read_admin_stats()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var response = await customer.Http.GetAsync("/api/admin/stats");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task AddKycAsync(TestUserClient tailor, string type)
    {
        var response = await tailor.Http.PostAsJsonAsync(
            "/api/tailors/me/kyc-documents",
            new KycUploadRequest(type, "application/pdf"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var upload = (await response.Content.ReadFromJsonAsync<KycUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
    }

    private static SaveTailorProfileRequest Details() => new(
        "KYC Stats Tailor",
        null,
        new TailorAddressDto("1 Stats Road", "Lagos", null, "NG", null),
        6.4541,
        3.3947,
        "Standard",
        7);
}
