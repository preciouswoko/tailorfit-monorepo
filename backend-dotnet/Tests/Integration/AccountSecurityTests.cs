using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Devices, geo-tagged events, sign-in codes for new devices and countries, alerts, "this wasn't me" and dormant
/// accounts (T08a).
/// </summary>
[Collection(IntegrationCollection.Name)]
public partial class AccountSecurityTests(TailorFitApiFactory api)
{
    private const string Password = "Security-Password-1";
    private const string PhoneDevice = "install-phone-0001";
    private const string NewPhone = "install-phone-0002";

    [Fact]
    public async Task Sign_up_remembers_the_first_device_and_geo_tags_the_event()
    {
        var (client, _, _) = await SignUpAsync("Customer", PhoneDevice, country: "NG", location: "6.4541,3.3947");

        var devices = await client.GetFromJsonAsync<List<KnownDeviceResponse>>("/api/security/me/devices");
        var events = await client.GetFromJsonAsync<PagedResponse<SecurityEventResponse>>("/api/security/me/events");

        var device = Assert.Single(devices!);
        Assert.Equal("Android app", device.Label);
        Assert.Equal("NG", device.LastCountry);
        var signUp = Assert.Single(events!.Items, e => e.Type == "SignUp");
        Assert.Equal("NG", signUp.Country);
        Assert.Equal(6.4541, signUp.Latitude);
        Assert.Equal(3.3947, signUp.Longitude);
    }

    [Fact]
    public async Task Signing_in_again_on_a_known_device_needs_no_code()
    {
        var (_, email, _) = await SignUpAsync("Tailor", PhoneDevice);

        var response = await LoginAsync(email, PhoneDevice);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_new_device_needs_the_emailed_code_and_the_owner_is_alerted()
    {
        var (owner, email, _) = await SignUpAsync("Rider", PhoneDevice);

        var login = await LoginAsync(email, NewPhone);
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var challenge = (await login.Content.ReadFromJsonAsync<LoginChallengeResponse>())!;
        Assert.Equal($"{email[0]}***@integration.test", challenge.SentTo);
        var code = CodeFrom(email);

        var wrong = await VerifyAsync(challenge.ChallengeId, code == "000000" ? "111111" : "000000", NewPhone);
        var right = await VerifyAsync(challenge.ChallengeId, code, NewPhone);
        var reused = await VerifyAsync(challenge.ChallengeId, code, NewPhone);

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        var devices = await owner.GetFromJsonAsync<List<KnownDeviceResponse>>("/api/security/me/devices");
        Assert.Equal(2, devices!.Count);
        // Only the device asking is marked current, so the app never offers to remove it.
        Assert.Single(devices, d => d.IsCurrent);
        Assert.Equal(devices.OrderBy(d => d.FirstSeenAtUtc).First().Id, devices.Single(d => d.IsCurrent).Id);
        var notifications = await owner.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(notifications!, n => n.Title == "New device signed in");

        // The device is known now.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, NewPhone)).StatusCode);
    }

    [Fact]
    public async Task A_new_device_is_refused_when_the_code_cannot_be_emailed()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);
        api.Emails.FailFor(email);

        var refused = await LoginAsync(email, NewPhone);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        // The device they already use still works.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, PhoneDevice)).StatusCode);
    }

    [Fact]
    public async Task Five_wrong_codes_end_the_challenge()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);
        var challenge = (await (await LoginAsync(email, NewPhone)).Content.ReadFromJsonAsync<LoginChallengeResponse>())!;
        var code = CodeFrom(email);
        var wrong = code == "000000" ? "111111" : "000000";

        for (var attempt = 0; attempt < 5; attempt++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyAsync(challenge.ChallengeId, wrong, NewPhone)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await VerifyAsync(challenge.ChallengeId, code, NewPhone)).StatusCode);
    }

    [Fact]
    public async Task A_new_country_on_a_known_device_needs_a_code_and_raises_an_alert()
    {
        var (owner, email, _) = await SignUpAsync("Customer", PhoneDevice, country: "NG");

        var login = await LoginAsync(email, PhoneDevice, country: "GB");
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var challenge = (await login.Content.ReadFromJsonAsync<LoginChallengeResponse>())!;
        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(challenge.ChallengeId, CodeFrom(email), PhoneDevice, "GB")).StatusCode);

        var notifications = await owner.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(notifications!, n => n.Title == "Unusual sign-in location");
    }

    [Fact]
    public async Task Repeated_wrong_passwords_alert_the_owner_once()
    {
        var (owner, email, _) = await SignUpAsync("Tailor", PhoneDevice);
        var client = api.CreateAnonymousClient();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        // From here the account is slowed down; a refused try isn't checked, so it isn't recorded either.
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"))).StatusCode);

        var notifications = await owner.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Single(notifications!, n => n.Title == "Someone is trying to sign in to your account");
        var events = await owner.GetFromJsonAsync<PagedResponse<SecurityEventResponse>>("/api/security/me/events?pageSize=50");
        Assert.Equal(5, events!.Items.Count(e => e.Type == "SignInFailed"));
    }

    [Fact]
    public async Task Five_wrong_passwords_make_even_the_right_one_wait_and_say_how_long()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);
        await GuessAsync(email, 5);

        var refused = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 30);
        Assert.Contains("Wait 1 minute and try again", await refused.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_strangers_guesses_never_lock_the_owner_out_of_their_own_phone()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);
        await GuessAsync(email, 5);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(email, NewPhone)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, PhoneDevice)).StatusCode);
        // The owner signing in doesn't give the stranger more tries.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(email, NewPhone)).StatusCode);
    }

    [Fact]
    public async Task Guesses_sent_at_the_same_time_cannot_get_past_the_limit()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);

        var statuses = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
            (await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"))).StatusCode));

        Assert.Equal(5, statuses.Count(s => s == HttpStatusCode.Unauthorized));
        Assert.Equal(15, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task An_email_without_an_account_is_slowed_the_same_way()
    {
        var unknown = $"nobody-{Guid.NewGuid():N}@integration.test";
        await GuessAsync(unknown, 5);

        var refused = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new LoginRequest($" {unknown.ToUpperInvariant()} ", "x"));

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
    }

    [Fact]
    public async Task The_right_password_and_a_password_reset_both_start_the_count_again()
    {
        var (_, email, _) = await SignUpAsync("Customer", PhoneDevice);
        await GuessAsync(email, 4);
        Assert.Equal(HttpStatusCode.Accepted, (await LoginAsync(email, NewPhone)).StatusCode);
        await GuessAsync(email, 5);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(email, NewPhone)).StatusCode);

        var anonymous = api.CreateAnonymousClient();
        await anonymous.PostAsJsonAsync("/api/auth/password-reset/request", new PasswordResetRequest(email));
        var link = api.Emails.SentTo(email).Last(e => e.Subject.Contains("Reset")).Text;
        var token = Uri.UnescapeDataString(Regex.Match(link, @"token=(\S+)").Groups[1].Value);
        var reset = await anonymous.PostAsJsonAsync("/api/auth/password-reset/confirm", new PasswordResetConfirmRequest(token, Password));

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await LoginAsync(email, NewPhone)).StatusCode);
    }

    [Theory]
    [InlineData("/api/users/me/password", """{"currentPassword":"wrong","newPassword":"NewPassword123!"}""")]
    [InlineData("/api/users/me/deletion", """{"password":"wrong","confirmation":"DELETE"}""")]
    public async Task Guessing_the_password_from_inside_a_session_is_slowed_too(string path, string body)
    {
        var (owner, _, _) = await SignUpAsync("Customer", PhoneDevice);

        for (var attempt = 0; attempt < 5; attempt++)
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(owner, path, body)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostJsonAsync(owner, path, body)).StatusCode);
    }

    private static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, string body) =>
        client.PostAsync(path, new StringContent(body, System.Text.Encoding.UTF8, "application/json"));

    private async Task GuessAsync(string email, int times)
    {
        var client = api.CreateAnonymousClient();
        for (var attempt = 0; attempt < times; attempt++)
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"))).StatusCode);
    }

    [Fact]
    public async Task Removing_a_device_ends_its_sessions_and_its_next_sign_in_needs_a_code()
    {
        var (owner, email, _) = await SignUpAsync("Customer", PhoneDevice);
        var challenge = (await (await LoginAsync(email, NewPhone)).Content.ReadFromJsonAsync<LoginChallengeResponse>())!;
        var other = (await (await VerifyAsync(challenge.ChallengeId, CodeFrom(email), NewPhone)).Content.ReadFromJsonAsync<AuthResponse>())!;

        var devices = await owner.GetFromJsonAsync<List<KnownDeviceResponse>>("/api/security/me/devices");
        var newest = devices!.OrderByDescending(d => d.FirstSeenAtUtc).First();
        var remove = await owner.DeleteAsync($"/api/security/me/devices/{newest.Id}");
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);

        var refresh = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(other.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await LoginAsync(email, NewPhone)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync($"/api/security/me/devices/{newest.Id}")).StatusCode);
    }

    [Fact]
    public async Task This_was_not_me_signs_out_every_session()
    {
        var (owner, _, auth) = await SignUpAsync("Rider", PhoneDevice);

        var response = await owner.PostAsync("/api/security/me/sign-out-everywhere", null);
        var refresh = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(auth.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Admins_are_never_asked_for_a_code_and_can_see_any_users_security()
    {
        var login = await api.LoginAdminAsync(Device($"admin-{Guid.NewGuid():N}", country: "US"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var adminClient = await api.CreateClientAsync(TestRoles.Admin);
        var (_, _, auth) = await SignUpAsync("Tailor", PhoneDevice, country: "NG");

        var overview = await adminClient.Http.GetFromJsonAsync<UserSecurityOverviewResponse>($"/api/admin/security/users/{auth.UserId}");
        var signUps = await adminClient.Http.GetFromJsonAsync<PagedResponse<SecurityEventResponse>>(
            $"/api/admin/security/events?type=SignUp&userId={auth.UserId}");
        var badType = await adminClient.Http.GetAsync("/api/admin/security/events?type=Nope");
        var missing = await adminClient.Http.GetAsync("/api/admin/security/users/USR-NOPE");

        Assert.Single(overview!.Devices);
        Assert.False(overview.IsDormant);
        Assert.Single(signUps!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Inactive_accounts_are_alerted_as_dormant_until_they_sign_in_again()
    {
        var (owner, email, auth) = await SignUpAsync("Rider", PhoneDevice);
        var later = DateTimeOffset.UtcNow.AddDays(91);

        using (var scope = api.Services.CreateScope())
        {
            var sweep = scope.ServiceProvider.GetRequiredService<AccountSecuritySweep>();
            var status = scope.ServiceProvider.GetRequiredService<IAccountStatus>();
            for (var run = 0; run < 50 && !await status.IsDormantAsync(auth.UserId); run++)
                await sweep.RunAsync(later);
            Assert.True(await status.IsDormantAsync(auth.UserId));
        }

        var notifications = await owner.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(notifications!, n => n.Title == "Your TailorFit account is dormant");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, PhoneDevice)).StatusCode);
        using var after = api.Services.CreateScope();
        Assert.False(await after.ServiceProvider.GetRequiredService<IAccountStatus>().IsDormantAsync(auth.UserId));
    }

    private async Task<(HttpClient Client, string Email, AuthResponse Auth)> SignUpAsync(
        string role, string deviceId, string? country = null, string? location = null)
    {
        var client = Device(deviceId, country, location);
        var email = $"sec-{Guid.NewGuid():N}@integration.test";
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, Password, "Security Tester", role, null, await api.TermsForAsync(role)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        return (client, email, auth);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string deviceId, string? country = null) =>
        Device(deviceId, country).PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));

    private Task<HttpResponseMessage> VerifyAsync(string challengeId, string code, string deviceId, string? country = null) =>
        Device(deviceId, country).PostAsJsonAsync("/api/auth/login/verify", new VerifyLoginRequest(challengeId, code));

    private HttpClient Device(string deviceId, string? country = null, string? location = null)
    {
        var client = api.CreateAnonymousClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TailorFitApp/1.0 (Android 14)");
        client.DefaultRequestHeaders.Add("X-TailorFit-Device-Id", deviceId);
        if (country is not null) client.DefaultRequestHeaders.Add(TailorFitApiFactory.CountryHeader, country);
        if (location is not null) client.DefaultRequestHeaders.Add("X-TailorFit-Location", location);
        return client;
    }

    private string CodeFrom(string email) =>
        CodePattern().Match(api.Emails.SentTo(email).Last(e => e.Subject.Contains("sign-in code")).Subject).Value;

    [GeneratedRegex("[0-9]{6}")]
    private static partial Regex CodePattern();
}
