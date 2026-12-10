using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T26: operations find any order, see who is on it, and every admin move is audit-logged.</summary>
[Collection(IntegrationCollection.Name)]
public class AdminOrdersTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Admins_find_an_order_by_id_or_by_a_persons_email_and_see_who_is_on_it()
    {
        var (customer, tailor, orderId) = await NewOrderAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var email = (await customer.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;

        var byId = await ListAsync(admin, $"?search={orderId[4..].ToLowerInvariant()}");
        var byEmail = await ListAsync(admin, $"?search={Uri.EscapeDataString(email.ToUpperInvariant())}");
        var byTailorId = await ListAsync(admin, $"?search={tailor.UserId}");

        foreach (var result in new[] { byId, byEmail, byTailorId })
        {
            var row = Assert.Single(result.Items, o => o.OrderId == orderId);
            Assert.Equal((customer.UserId, "Test Customer"), (row.Customer.UserId, row.Customer.FullName));
            Assert.Equal((tailor.UserId, "Test Tailor"), (row.Tailor.UserId, row.Tailor.FullName));
            Assert.Equal("Placed", row.Status);
        }
        Assert.Single(byEmail.Items);
    }

    [Fact]
    public async Task Status_and_group_filters_narrow_the_table_and_bad_filters_are_400()
    {
        var (customer, _, orderId) = await NewOrderAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var placed = await ListAsync(admin, $"?status=placed&search={customer.UserId}");
        var inProgress = await ListAsync(admin, $"?group=InProgress&search={customer.UserId}");
        var completed = await ListAsync(admin, $"?group=Completed&search={customer.UserId}");

        Assert.Equal(orderId, Assert.Single(placed.Items).OrderId);
        Assert.Equal(orderId, Assert.Single(inProgress.Items).OrderId);
        Assert.Empty(completed.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/orders?status=Lost")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/orders?status=Placed&group=Completed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync($"/api/admin/orders?search={new string('x', 101)}")).StatusCode);
    }

    [Fact]
    public async Task The_detail_has_everyones_contact_details_and_the_moves_an_admin_can_make()
    {
        var (customer, tailor, orderId) = await NewOrderAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var detail = (await admin.Http.GetFromJsonAsync<AdminOrderDetailResponse>($"/api/admin/orders/{orderId}"))!;

        Assert.Equal(orderId, detail.Order.OrderId);
        Assert.Equal(customer.UserId, detail.Customer.UserId);
        Assert.EndsWith("@integration.test", detail.Customer.Email);
        Assert.Equal(tailor.UserId, detail.Tailor.UserId);
        Assert.Empty(detail.Riders);
        Assert.Contains("Cancelled", detail.Order.NextActions);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.GetAsync("/api/admin/orders/ORD-NOPE")).StatusCode);
    }

    [Fact]
    public async Task An_admin_move_is_audit_logged_with_the_reason_but_a_tailor_move_is_not()
    {
        var (_, tailor, orderId) = await NewOrderAsync();
        var (_, _, cancelledId) = await NewOrderAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        (await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Accepted", null, null)))
            .EnsureSuccessStatusCode();
        (await admin.Http.PostAsJsonAsync($"/api/orders/{cancelledId}/transitions",
            new OrderTransitionRequest("Cancelled", "Customer asked support to cancel", null))).EnsureSuccessStatusCode();

        var accepted = await AuditAsync(admin, orderId);
        var cancelled = await AuditAsync(admin, cancelledId);

        Assert.Empty(accepted.Items);
        var entry = Assert.Single(cancelled.Items);
        Assert.Equal((AuditActions.OrderMovedByAdmin, admin.UserId), (entry.Action, entry.ActorUserId));
        Assert.Equal("Placed -> Cancelled: Customer asked support to cancel", entry.Details);
    }

    private static async Task<PagedResponse<AdminOrderSummaryResponse>> ListAsync(TestUserClient admin, string query) =>
        (await admin.Http.GetFromJsonAsync<PagedResponse<AdminOrderSummaryResponse>>($"/api/admin/orders{query}"))!;

    private static async Task<PagedResponse<AuditEntryResponse>> AuditAsync(TestUserClient admin, string orderId) =>
        (await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
            $"/api/admin/audit?subjectType={AuditSubjectTypes.Order}&subjectId={orderId}"))!;

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> NewOrderAsync()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var order = Unit.OrderTransitionTests.Place("Admin desk kaftan", 30_000_00, false, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);

        using var scope = api.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        orders.Add(order);
        Assert.True(await orders.TrySaveChangesAsync());
        return (customer, tailor, order.Id);
    }
}
