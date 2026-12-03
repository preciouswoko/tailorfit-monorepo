using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Admin.Contracts;
using TailorFit.Modules.Support.Contracts;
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
        Assert.Equal(0, after.PendingKyc);
    }

    [Fact]
    public async Task Non_admins_cannot_read_admin_stats()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var response = await customer.Http.GetAsync("/api/admin/stats");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
