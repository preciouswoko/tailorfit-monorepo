using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Scoped admin permissions hold on every endpoint an admin can reach, and changes to a staff account apply at once.</summary>
[Collection(IntegrationCollection.Name)]
public class AdminAccessTests(TailorFitApiFactory api)
{
    private const string TemporaryPassword = "Temporary-Password-1";
    private const string ChosenPassword = "Chosen-Password-1";

    [Theory]
    [InlineData("GET", "/api/orders/ORD-UNKNOWN", "orders")]
    [InlineData("GET", "/api/orders/ORD-UNKNOWN/timeline", "orders")]
    [InlineData("POST", "/api/orders/ORD-UNKNOWN/transitions", "orders")]
    [InlineData("GET", "/api/orders/ORD-UNKNOWN/tracking", "orders")]
    [InlineData("GET", "/api/payments/PAY-UNKNOWN", "finance")]
    [InlineData("GET", "/api/support/tickets", "support")]
    [InlineData("POST", "/api/support/tickets/TKT-UNKNOWN/reopen", "support")]
    public async Task Shared_endpoints_need_the_matching_admin_permission(string method, string path, string permission)
    {
        var allowed = await StaffAsync(permission);
        var other = await StaffAsync("content");

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(other.Http, method, path)).StatusCode);
        var status = (await SendAsync(allowed.Http, method, path)).StatusCode;
        Assert.True(status is HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.BadRequest, $"{method} {path}: {status}");
    }

    [Fact]
    public async Task A_suspended_admin_loses_access_at_once_and_cannot_renew_it()
    {
        var root = await api.CreateClientAsync(TestRoles.Admin);
        var staff = await StaffAsync("super_admin");

        (await root.Http.PostAsync($"/api/admin/staff/{staff.UserId}/suspend", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.Http.GetAsync("/api/admin/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.Http.PostAsync($"/api/admin/staff/{staff.UserId}/reactivate", null)).StatusCode);
        var renew = await staff.Http.PostAsJsonAsync("/api/users/me/password", new ChangePasswordRequest(ChosenPassword, "Another-Password-1"));
        Assert.Equal(HttpStatusCode.Unauthorized, renew.StatusCode);
    }

    [Fact]
    public async Task Removing_a_permission_applies_to_the_current_session()
    {
        var root = await api.CreateClientAsync(TestRoles.Admin);
        var staff = await StaffAsync("finance", "support");
        Assert.Equal(HttpStatusCode.OK, (await staff.Http.GetAsync("/api/admin/payouts")).StatusCode);

        (await root.Http.PatchAsJsonAsync($"/api/admin/staff/{staff.UserId}", new { permissions = new[] { "support" } })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.Http.GetAsync("/api/admin/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.Http.GetAsync("/api/admin/support/tickets")).StatusCode);
    }

    [Fact]
    public async Task Choosing_a_password_by_email_ends_the_temporary_password_reminder()
    {
        var staff = await StaffWithTemporaryPasswordAsync("support");
        var before = await staff.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        Assert.True(before!.MustChangePassword);

        var anonymous = api.CreateAnonymousClient();
        await anonymous.PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(before.Email));
        var token = Regex.Match(api.Emails.SentTo(before.Email).Last().Text, @"token=([\w%\-\.~]+)").Groups[1].Value;
        var confirm = await anonymous.PostAsJsonAsync(
            "/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(Uri.UnescapeDataString(token), ChosenPassword));

        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        Assert.False((await staff.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.MustChangePassword);
    }

    [Fact]
    public async Task A_temporary_password_opens_nothing_until_it_is_changed()
    {
        var staff = await StaffWithTemporaryPasswordAsync("super_admin");

        foreach (var path in new[] { "/api/admin/staff", "/api/admin/orders", "/api/support/tickets", "/api/security/me/events" })
        {
            var blocked = await staff.Http.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
            Assert.Equal(PasswordChangeRequiredResponse.ErrorCode,
                (await blocked.Content.ReadFromJsonAsync<PasswordChangeRequiredResponse>())!.Code);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.Http.PostAsync("/hubs/tailorfit/negotiate?negotiateVersion=1", null)).StatusCode);
        Assert.True((await staff.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.MustChangePassword);

        await ChoosePasswordAsync(staff.Http);

        Assert.Equal(HttpStatusCode.OK, (await staff.Http.GetAsync("/api/admin/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.Http.PostAsync("/hubs/tailorfit/negotiate?negotiateVersion=1", null)).StatusCode);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path) =>
        method == "GET"
            ? client.GetAsync(path)
            : client.PostAsJsonAsync(path, new { to = "Accepted", reason = "Still unresolved" });

    private async Task<TestUserClient> StaffAsync(params string[] permissions)
    {
        var staff = await StaffWithTemporaryPasswordAsync(permissions);
        await ChoosePasswordAsync(staff.Http);
        return staff;
    }

    private static async Task ChoosePasswordAsync(HttpClient client)
    {
        var changed = await client.PostAsJsonAsync("/api/users/me/password", new ChangePasswordRequest(TemporaryPassword, ChosenPassword));
        changed.EnsureSuccessStatusCode();
        var auth = (await changed.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
    }

    private async Task<TestUserClient> StaffWithTemporaryPasswordAsync(params string[] permissions)
    {
        var root = await api.CreateClientAsync(TestRoles.Admin);
        var email = $"staff-{Guid.NewGuid():N}@integration.test";
        var created = await root.Http.PostAsJsonAsync("/api/admin/staff",
            new CreateAdminStaffRequest(email, "Test Staff", null, null, null, TemporaryPassword, permissions));
        created.EnsureSuccessStatusCode();

        var client = api.CreateAnonymousClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TemporaryPassword));
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return new TestUserClient(client, auth.UserId, auth.Role);
    }
}
