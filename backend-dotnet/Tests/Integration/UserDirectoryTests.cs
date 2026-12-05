using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T08: admins can find any account by role, email, name or phone, then read its accepted terms.</summary>
[Collection(IntegrationCollection.Name)]
public class UserDirectoryTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Admins_search_by_email_name_and_phone()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var nameToken = $"Name{Guid.NewGuid():N}"[..16];
        var phone = $"+23480{DateTime.UtcNow.Ticks % 100000000:D8}";
        var fullName = $"{nameToken} Person";
        var email = $"directory-{suffix}@integration.test";
        var user = await RegisterAsync(email, fullName, TestRoles.Customer, phone);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var byEmail = await SearchAsync(admin, $"?search={suffix.ToUpperInvariant()}&role=Customer");
        var byName = await SearchAsync(admin, $"?search={nameToken.ToUpperInvariant()}&role=customer");
        var byPhone = await SearchAsync(admin, $"?search={Uri.EscapeDataString(phone)}&role=Customer");
        var wrongRole = await SearchAsync(admin, $"?search={suffix}&role=Rider");
        var row = Assert.Single(byEmail.Items, u => u.UserId == user.UserId);

        Assert.Equal(email, row.Email);
        Assert.Equal(fullName, row.FullName);
        Assert.Equal(phone, row.PhoneNumber);
        Assert.Equal(TestRoles.Customer, row.Role);
        Assert.Equal(user.UserId, Assert.Single(byName.Items, u => u.UserId == user.UserId).UserId);
        Assert.Equal(user.UserId, Assert.Single(byPhone.Items, u => u.UserId == user.UserId).UserId);
        Assert.DoesNotContain(wrongRole.Items, u => u.UserId == user.UserId);
    }

    [Fact]
    public async Task An_unknown_role_is_rejected()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var response = await admin.Http.GetAsync("/api/admin/users?role=SuperAdmin");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_detail_panel_shows_the_terms_the_user_accepted()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var detail = await admin.Http.GetFromJsonAsync<AdminUserDetail>($"/api/admin/users/{rider.UserId}");
        var missing = await admin.Http.GetAsync($"/api/admin/users/{Guid.NewGuid():N}");

        Assert.Equal(rider.UserId, detail!.UserId);
        Assert.Equal(TestRoles.Rider, detail.Role);
        Assert.Contains(detail.TermsAccepted, t => t.Kind == "RiderAgreement");
        Assert.All(detail.TermsAccepted, t => Assert.False(string.IsNullOrWhiteSpace(t.Version)));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task The_directory_pages_newest_first()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        for (var i = 0; i < 3; i++)
            await RegisterAsync($"paged-{i}-{suffix}@integration.test", $"Paged {i} {suffix}", TestRoles.Customer, null);

        var firstPage = await SearchAsync(admin, $"?search={suffix}&page=1&pageSize=2");
        var secondPage = await SearchAsync(admin, $"?search={suffix}&page=2&pageSize=2");

        Assert.Equal(3, firstPage.Total);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Single(secondPage.Items);
        Assert.Equal(3, firstPage.Items.Concat(secondPage.Items).Select(u => u.UserId).Distinct().Count());
        Assert.True(firstPage.Items.Zip(firstPage.Items.Skip(1)).All(pair => pair.First.CreatedAtUtc >= pair.Second.CreatedAtUtc));
    }

    private async Task<AuthResponse> RegisterAsync(string email, string fullName, string role, string? phone)
    {
        var client = api.CreateAnonymousClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(email, $"It-{Guid.NewGuid():N}", fullName, role, phone, await api.TermsForAsync(role)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private static async Task<PagedResponse<AdminUserSummary>> SearchAsync(TestUserClient admin, string query) =>
        (await admin.Http.GetFromJsonAsync<PagedResponse<AdminUserSummary>>($"/api/admin/users{query}"))!;
}
