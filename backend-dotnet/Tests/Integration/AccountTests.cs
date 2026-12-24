using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T04: phone numbers, profile, refresh-token sessions, password reset and NDPA consent.</summary>
[Collection(IntegrationCollection.Name)]
public partial class AccountTests(TailorFitApiFactory api)
{
    private const string Password = "Correct-horse-1";

    [Fact]
    public async Task A_user_can_register_with_a_phone_number_and_sign_in_with_it()
    {
        var phone = NewPhone();
        var registered = await RegisterAsync(NewEmail(), phone: $"{phone[..4]} {phone[4..7]} {phone[7..]}");

        var login = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(null, Password, phone));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(registered.UserId, (await login.Content.ReadFromJsonAsync<AuthResponse>())!.UserId);
    }

    [Fact]
    public async Task Phone_numbers_must_be_international_and_unique()
    {
        var phone = NewPhone();
        await RegisterAsync(NewEmail(), phone: phone);
        var client = api.CreateAnonymousClient();

        var local = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(NewEmail(), Password, "Ada", "Customer", "08012345678", await api.TermsForAsync("Customer")));
        var taken = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(NewEmail(), Password, "Ada", "Customer", phone, await api.TermsForAsync("Customer")));

        Assert.Equal(HttpStatusCode.BadRequest, local.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task A_user_reads_and_updates_their_own_profile()
    {
        var user = await api.CreateClientAsync(TestRoles.Tailor);
        var phone = NewPhone();

        var update = await user.Http.PatchAsJsonAsync("/api/users/me", new UpdateProfileRequest("Ngozi Okafor", phone));
        var profile = await user.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        var clear = await user.Http.PatchAsJsonAsync("/api/users/me", new UpdateProfileRequest(null, ""));

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(user.UserId, profile!.UserId);
        Assert.Equal("Ngozi Okafor", profile.FullName);
        Assert.Equal(phone, profile.PhoneNumber);
        Assert.Equal("Tailor", profile.Role);
        Assert.Null((await clear.Content.ReadFromJsonAsync<UserProfileResponse>())!.PhoneNumber);
    }

    [Fact]
    public async Task Gender_is_set_at_sign_up_and_changed_on_the_profile()
    {
        var email = NewEmail();
        var terms = await api.TermsForAsync("Customer");
        var http = api.CreateAnonymousClient();
        var invalid = await http.PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(email, Password, "Ada Obi", "Customer", null, terms, "Woman"));
        var registered = await http.PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(email, Password, "Ada Obi", "Customer", null, terms, "Female"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var session = (await registered.Content.ReadFromJsonAsync<AuthResponse>())!;
        http.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);

        Assert.Equal("Female", (await http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Gender);

        var changed = await http.PatchAsJsonAsync("/api/users/me", new UpdateProfileRequest(null, null, Gender: "Male"));
        Assert.Equal("Male", (await changed.Content.ReadFromJsonAsync<UserProfileResponse>())!.Gender);
        var refused = await http.PatchAsJsonAsync("/api/users/me", new UpdateProfileRequest(null, null, Gender: "Woman"));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var detail = await admin.Http.GetFromJsonAsync<AdminUserDetail>($"/api/admin/users/{session.UserId}");
        Assert.Equal("Male", detail!.Gender);
        Assert.Contains(detail.ProfileChanges!, c => c is { FieldName: "Gender", OldValue: "Female", NewValue: "Male" });
    }

    [Fact]
    public async Task Access_tokens_are_short_lived_and_refresh_rotates_the_refresh_token()
    {
        var session = await RegisterAsync(NewEmail());
        var client = api.CreateAnonymousClient();

        var refreshed = await RefreshAsync(client, session.RefreshToken);
        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(session.RefreshToken));
        var afterReplay = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(refreshed!.RefreshToken));

        Assert.InRange(session.AccessTokenExpiresAtUtc - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(16));
        Assert.NotEqual(session.RefreshToken, refreshed.RefreshToken);
        Assert.Equal(session.UserId, refreshed.UserId);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        // Reusing an old token revokes the whole session, so the newest token stops working too.
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Two_refreshes_racing_with_one_token_cannot_both_succeed()
    {
        var session = await RegisterAsync(NewEmail());

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(session.RefreshToken))));

        Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.OK) <= 1);
        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized }));
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var session = await RegisterAsync(NewEmail());
        var client = api.CreateAnonymousClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest(session.RefreshToken));
        var refresh = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(session.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Password_reset_link_works_once_and_signs_out_other_sessions()
    {
        var email = NewEmail();
        var session = await RegisterAsync(email);
        var client = api.CreateAnonymousClient();

        var request = await client.PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(email.ToUpperInvariant()));
        var token = ResetToken(api.Emails.SentTo(email).Single());
        var confirm = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(token, "Brand-new-pass-2"));
        var reuse = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(token, "Another-pass-3"));
        var oldPassword = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        var newPassword = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Brand-new-pass-2"));
        var oldSession = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(session.RefreshToken));

        Assert.Equal(HttpStatusCode.Accepted, request.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
    }

    [Fact]
    public async Task Password_reset_does_not_reveal_whether_an_account_exists()
    {
        var unknown = NewEmail();

        var response = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(unknown));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(api.Emails.SentTo(unknown));
    }

    [Fact]
    public async Task Requesting_a_new_reset_link_cancels_the_previous_one()
    {
        var email = NewEmail();
        await RegisterAsync(email);
        var client = api.CreateAnonymousClient();

        await client.PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(email));
        await client.PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(email));
        var links = api.Emails.SentTo(email).Select(ResetToken).ToList();

        var first = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(links[0], "Brand-new-pass-2"));
        var second = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(links[1], "Brand-new-pass-2"));

        Assert.Equal(HttpStatusCode.BadRequest, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
    }

    [Fact]
    public async Task Scanning_requires_current_consent_which_can_be_withdrawn()
    {
        var user = await api.CreateClientAsync(TestRoles.Customer);
        var scan = new CreateScanRequest(170, null);

        var withoutConsent = await user.Http.PostAsJsonAsync("/api/scans", scan);
        var oldVersion = await user.Http.PostAsJsonAsync("/api/users/me/consents", new GrantConsentRequest(ConsentPurposes.BodyScanProcessing, "2020-01-01"));
        await user.GrantBodyScanConsentAsync();
        var profile = await user.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        var withConsent = await user.Http.PostAsJsonAsync("/api/scans", scan);
        var withdraw = await user.Http.DeleteAsync($"/api/users/me/consents/{ConsentPurposes.BodyScanProcessing}");
        var afterWithdraw = await user.Http.PostAsJsonAsync("/api/scans", scan);

        Assert.Equal(HttpStatusCode.PreconditionRequired, withoutConsent.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, oldVersion.StatusCode);
        var consent = Assert.Single(profile!.Consents);
        Assert.Equal(TestUserClient.BodyScanPolicyVersion, consent.PolicyVersion);
        Assert.Equal(HttpStatusCode.Created, withConsent.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, withdraw.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, afterWithdraw.StatusCode);
    }

    private async Task<AuthResponse> RegisterAsync(string email, string? phone = null)
    {
        var response = await api.CreateAnonymousClient().PostAsJsonAsync(
            "/api/auth/register", new RegisterRequest(email, Password, "Ada Obi", "Customer", phone, await api.TermsForAsync("Customer")));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    private static async Task<AuthResponse?> RefreshAsync(HttpClient client, string refreshToken)
    {
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(refreshToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AuthResponse>();
    }

    private static string ResetToken(SentEmail email)
    {
        var match = ResetLink().Match(email.Text);
        Assert.True(match.Success, "The email should contain the reset link.");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }

    [GeneratedRegex(@"https://app\.integration\.test/reset-password\?token=(\S+)")]
    private static partial Regex ResetLink();

    private static string NewEmail() => $"account-{Guid.NewGuid():N}@integration.test";

    private static string NewPhone() => "+23480" + Random.Shared.NextInt64(10_000_000, 99_999_999);
}
