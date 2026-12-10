using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Support.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T26: one support desk for customers, tailors and riders, linked to orders; resolutions are audit-logged.</summary>
[Collection(IntegrationCollection.Name)]
public class SupportDeskTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task The_desk_finds_tickets_by_order_requester_and_role_with_contact_details()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var orderId = $"ORD-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
        var customerTicket = await OpenAsync(customer, orderId, "Wrong size");
        var riderTicket = await OpenAsync(rider, orderId, "Tailor was closed");
        var email = (await customer.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;

        var byOrder = await ListAsync(admin, $"?orderId={orderId}");
        var riders = await ListAsync(admin, $"?orderId={orderId}&role=rider");
        var byEmail = await ListAsync(admin, $"?search={Uri.EscapeDataString(email)}");

        Assert.Equal(
            new[] { customerTicket.Id, riderTicket.Id }.Order(StringComparer.Ordinal),
            byOrder.Items.Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.Equal(riderTicket.Id, Assert.Single(riders.Items).Id);
        var row = Assert.Single(byEmail.Items);
        Assert.Equal((customer.UserId, "Customer", "Test Customer", email), (row.Requester.UserId, row.Requester.Role, row.Requester.FullName, row.Requester.Email));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/support/tickets?status=Closed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/support/tickets?role=Robot")).StatusCode);
    }

    [Fact]
    public async Task Resolving_needs_an_action_and_note_happens_once_and_is_audit_logged()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var ticket = await OpenAsync(customer, null, "Refund still missing");

        var noNote = await ResolveAsync(admin, ticket.Id, "IssueRefund", "  ");
        var badAction = await ResolveAsync(admin, ticket.Id, "Teleport", "Sorted");
        var resolved = await ResolveAsync(admin, ticket.Id, "issuerefund", "We sent your refund today.");
        var again = await ResolveAsync(admin, ticket.Id, "IssueRefund", "Twice");
        var detail = (await admin.Http.GetFromJsonAsync<AdminTicketResponse>($"/api/admin/support/tickets/{ticket.Id}"))!;
        var audit = (await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
            $"/api/admin/audit?subjectType={AuditSubjectTypes.SupportTicket}&subjectId={ticket.Id}"))!;

        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badAction.StatusCode);
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal(("Resolved", "IssueRefund: We sent your refund today.", admin.UserId), (detail.Status, detail.ResolutionNote, detail.ResolvedByUserId));
        Assert.NotNull(detail.ResolvedAtUtc);
        var entry = Assert.Single(audit.Items);
        Assert.Equal((AuditActions.SupportTicketResolved, admin.UserId), (entry.Action, entry.ActorUserId));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.GetAsync("/api/admin/support/tickets/TKT-NOPE")).StatusCode);
    }

    private static async Task<TicketResponse> OpenAsync(TestUserClient who, string? orderId, string subject)
    {
        var response = await who.Http.PostAsJsonAsync("/api/support/tickets", new CreateTicketRequest(orderId, subject, "Details here"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TicketResponse>())!;
    }

    private static Task<HttpResponseMessage> ResolveAsync(TestUserClient admin, string ticketId, string action, string note) =>
        admin.Http.PostAsJsonAsync($"/api/support/tickets/{ticketId}/resolve", new ResolveTicketRequest(action, note));

    private static async Task<PagedResponse<AdminTicketResponse>> ListAsync(TestUserClient admin, string query) =>
        (await admin.Http.GetFromJsonAsync<PagedResponse<AdminTicketResponse>>($"/api/admin/support/tickets{query}"))!;
}
