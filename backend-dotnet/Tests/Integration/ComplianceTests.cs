using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Next of kin, guarantors and their investigation, due diligence levels and the blacklist (T08b).</summary>
[Collection(IntegrationCollection.Name)]
public class ComplianceTests(TailorFitApiFactory api)
{
    private const string Password = "Compliance-Password-1";

    [Fact]
    public async Task A_new_account_starts_at_None_and_says_what_is_missing()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var riderStatus = await StatusAsync(rider.Http);
        var customerStatus = await StatusAsync(customer.Http);

        Assert.Equal("None", riderStatus.Level);
        Assert.Contains("Add your phone number to your account.", riderStatus.Missing);
        Assert.Contains("Add your next of kin.", riderStatus.Missing);
        Assert.Contains("Add 2 guarantors.", riderStatus.Missing);
        Assert.Equal(2, riderStatus.GuarantorsRequired);
        Assert.False(riderStatus.CanRiderGoOnline);
        Assert.Equal(0, customerStatus.GuarantorsRequired);
    }

    [Fact]
    public async Task A_customer_with_a_phone_and_next_of_kin_is_Basic()
    {
        var (customer, _, _) = await SignUpAsync(TestRoles.Customer);

        var saved = await customer.PutAsJsonAsync("/api/compliance/me/next-of-kin", Kin());
        var status = (await saved.Content.ReadFromJsonAsync<DueDiligenceStatusResponse>())!;

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal("Basic", status.Level);
        Assert.Equal(["Verify your identity (KYC)."], status.Missing);
        Assert.Equal("Mother", status.NextOfKin!.Relationship);

        // Saving again replaces it.
        var replaced = await customer.PutAsJsonAsync("/api/compliance/me/next-of-kin", Kin() with { Relationship = "Brother" });
        Assert.Equal("Brother", (await replaced.Content.ReadFromJsonAsync<DueDiligenceStatusResponse>())!.NextOfKin!.Relationship);
    }

    [Fact]
    public async Task Next_of_kin_needs_every_field()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var response = await customer.Http.PutAsJsonAsync("/api/compliance/me/next-of-kin", Kin() with { PhoneNumber = "08012345678" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_rider_with_two_guarantors_and_one_verified_can_go_online()
    {
        var (rider, _, auth) = await SignUpAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await rider.PutAsJsonAsync("/api/compliance/me/next-of-kin", Kin());

        var first = await AddGuarantorAsync(rider, Guarantor());
        var second = await AddGuarantorAsync(rider, Guarantor());
        Assert.Equal("Pending", first.Status);
        Assert.StartsWith("*", first.IdNumber);
        Assert.Equal(4, first.IdNumber.TrimStart('*').Length);

        var queue = await admin.Http.GetFromJsonAsync<PagedResponse<AdminGuarantorResponse>>("/api/admin/compliance/guarantors?pageSize=50");
        var pages = queue!.Total;
        var listed = await FindInQueueAsync(admin.Http, first.Id, pages);
        Assert.Equal(auth.UserId, listed.UserId);
        Assert.Equal("Rider", listed.UserRole);
        Assert.DoesNotContain("*", listed.IdNumber);

        var notChecked = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{first.Id}/verify", new VerifyGuarantorRequest(true, false, true, null));
        Assert.Equal(HttpStatusCode.BadRequest, notChecked.StatusCode);

        var verified = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{first.Id}/verify", new VerifyGuarantorRequest(true, true, true, "Called and visited."));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var decision = (await verified.Content.ReadFromJsonAsync<AdminGuarantorResponse>())!;
        Assert.Equal("Verified", decision.Status);
        Assert.Equal("Called and visited.", decision.Investigation.Notes);

        var again = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{first.Id}/verify", new VerifyGuarantorRequest(true, true, true, null));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var status = await StatusAsync(rider);
        Assert.Equal("Verified", status.Level);
        Assert.True(status.CanRiderGoOnline);
        Assert.Contains(status.Guarantors, g => g.Id == second.Id && g.Status == "Pending");

        using var scope = api.Services.CreateScope();
        var dueDiligence = scope.ServiceProvider.GetRequiredService<IDueDiligence>();
        Assert.True(await dueDiligence.CanRiderGoOnlineAsync(auth.UserId));
        Assert.Equal("Verified", await dueDiligence.GetLevelAsync(auth.UserId));

        var notifications = await rider.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(notifications!, n => n.Title == "Guarantor verified");
    }

    [Fact]
    public async Task One_guarantor_is_not_enough_for_a_rider_even_when_verified()
    {
        var (rider, _, _) = await SignUpAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await rider.PutAsJsonAsync("/api/compliance/me/next-of-kin", Kin());
        var only = await AddGuarantorAsync(rider, Guarantor());
        await admin.Http.PostAsJsonAsync($"/api/admin/compliance/guarantors/{only.Id}/verify", new VerifyGuarantorRequest(true, true, true, null));

        var status = await StatusAsync(rider);

        Assert.Equal("Basic", status.Level);
        Assert.False(status.CanRiderGoOnline);
        Assert.Contains("Add 1 more guarantor.", status.Missing);
    }

    [Fact]
    public async Task Guarantor_rules_limit_count_self_and_duplicates()
    {
        var (rider, _, _) = await SignUpAsync(TestRoles.Rider, phone: out var ownPhone);

        var self = await rider.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor() with { PhoneNumber = ownPhone });
        var first = Guarantor();
        await AddGuarantorAsync(rider, first);
        var samePerson = await rider.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor() with { IdNumber = first.IdNumber });
        await AddGuarantorAsync(rider, Guarantor());
        var third = await rider.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor());
        var badId = await rider.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor() with { IdType = "Library card" });

        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, samePerson.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, third.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badId.StatusCode);
    }

    [Fact]
    public async Task Racing_adds_never_exceed_two_guarantors()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => rider.Http.PostAsJsonAsync("/api/compliance/me/guarantors", Guarantor())));

        Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.Created) <= 2);
        Assert.True((await StatusAsync(rider.Http)).Guarantors.Count <= 2);
    }

    [Fact]
    public async Task A_rejected_guarantor_can_be_corrected_and_a_verified_one_is_locked()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var toReject = await AddGuarantorAsync(rider.Http, Guarantor());
        var toVerify = await AddGuarantorAsync(rider.Http, Guarantor());

        var noReason = await admin.Http.PostAsJsonAsync($"/api/admin/compliance/guarantors/{toReject.Id}/reject", new RejectGuarantorRequest(" ", null));
        var rejected = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{toReject.Id}/reject", new RejectGuarantorRequest("Phone number did not answer.", "Tried 3 times."));
        await admin.Http.PostAsJsonAsync($"/api/admin/compliance/guarantors/{toVerify.Id}/verify", new VerifyGuarantorRequest(true, true, true, null));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);

        var mine = (await StatusAsync(rider.Http)).Guarantors.Single(g => g.Id == toReject.Id);
        Assert.Equal("Rejected", mine.Status);
        Assert.Equal("Phone number did not answer.", mine.RejectionReason);

        var corrected = await rider.Http.PutAsJsonAsync($"/api/compliance/me/guarantors/{toReject.Id}", Guarantor());
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        Assert.Equal("Pending", (await corrected.Content.ReadFromJsonAsync<GuarantorResponse>())!.Status);

        var changeVerified = await rider.Http.PutAsJsonAsync($"/api/compliance/me/guarantors/{toVerify.Id}", Guarantor());
        var removeVerified = await rider.Http.DeleteAsync($"/api/compliance/me/guarantors/{toVerify.Id}");
        var removePending = await rider.Http.DeleteAsync($"/api/compliance/me/guarantors/{toReject.Id}");
        Assert.Equal(HttpStatusCode.Conflict, changeVerified.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, removeVerified.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removePending.StatusCode);
        Assert.Single((await StatusAsync(rider.Http)).Guarantors);
    }

    [Fact]
    public async Task Users_cannot_touch_someone_elses_guarantor()
    {
        var owner = await api.CreateClientAsync(TestRoles.Rider);
        var other = await api.CreateClientAsync(TestRoles.Rider);
        var guarantor = await AddGuarantorAsync(owner.Http, Guarantor());

        var change = await other.Http.PutAsJsonAsync($"/api/compliance/me/guarantors/{guarantor.Id}", Guarantor());
        var remove = await other.Http.DeleteAsync($"/api/compliance/me/guarantors/{guarantor.Id}");

        Assert.Equal(HttpStatusCode.NotFound, change.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, remove.StatusCode);
    }

    [Fact]
    public async Task A_blacklisted_person_cannot_be_a_guarantor()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var banned = Guarantor();
        await BlacklistAsync(admin.Http, "IdNumber", banned.IdNumber!.ToLowerInvariant());

        var response = await rider.Http.PostAsJsonAsync("/api/compliance/me/guarantors", banned);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_guarantor_blacklisted_after_submission_cannot_be_verified()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var request = Guarantor();
        var guarantor = await AddGuarantorAsync(rider.Http, request);
        await BlacklistAsync(admin.Http, "Phone", request.PhoneNumber!);

        var verify = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{guarantor.Id}/verify", new VerifyGuarantorRequest(true, true, true, null));

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
    }

    [Fact]
    public async Task A_blacklisted_email_or_device_cannot_sign_up()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var email = $"banned-{Guid.NewGuid():N}@integration.test";
        var device = $"banned-{Guid.NewGuid():N}"[..20];
        await BlacklistAsync(admin.Http, "Email", email.ToUpperInvariant());
        await BlacklistAsync(admin.Http, "Device", device);

        var byEmail = await Device(null).PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, Password, "Banned", "Rider", null, await api.TermsForAsync("Rider")));
        var byDevice = await Device(device).PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"fresh-{Guid.NewGuid():N}@integration.test", Password, "Fresh", "Rider", null, await api.TermsForAsync("Rider")));

        Assert.Equal(HttpStatusCode.Forbidden, byEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byDevice.StatusCode);
    }

    [Fact]
    public async Task Blacklisting_a_phone_blocks_sign_in_and_ends_the_session_until_lifted()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, email, auth) = await SignUpAsync(TestRoles.Rider, phone: out var phone);
        var entry = await BlacklistAsync(admin.Http, "Phone", phone);

        var wrongPassword = await Device(DeviceId).PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password-1"));
        var login = await Device(DeviceId).PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        var refresh = await Device(DeviceId).PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(auth.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, refresh.StatusCode);

        var noReason = await admin.Http.PostAsJsonAsync($"/api/admin/compliance/blacklist/{entry.Id}/remove", new RemoveBlacklistEntryRequest(""));
        var lifted = await admin.Http.PostAsJsonAsync($"/api/admin/compliance/blacklist/{entry.Id}/remove", new RemoveBlacklistEntryRequest("Identity confirmed."));
        var liftedAgain = await admin.Http.PostAsJsonAsync($"/api/admin/compliance/blacklist/{entry.Id}/remove", new RemoveBlacklistEntryRequest("Again."));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, liftedAgain.StatusCode);

        // The old session stays ended; signing in works again.
        var oldRefresh = await Device(DeviceId).PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest(auth.RefreshToken));
        var loginAgain = await Device(DeviceId).PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        Assert.Equal(HttpStatusCode.Unauthorized, oldRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loginAgain.StatusCode);
    }

    [Fact]
    public async Task The_blacklist_rejects_duplicates_and_bad_values_and_can_be_searched()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var account = $"{Random.Shared.NextInt64(1_000_000_000, 9_999_999_999)}";
        var entry = await BlacklistAsync(admin.Http, "BankAccount", account, reason: "Chargeback fraud ring");

        var duplicate = await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("BankAccount", account[..3] + " " + account[3..], "Again", null));
        var badPhone = await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Phone", "0801234", "Bad", null));
        var badKind = await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Address", "1 Road", "Bad", null));
        var found = await admin.Http.GetFromJsonAsync<PagedResponse<BlacklistEntryResponse>>(
            $"/api/admin/compliance/blacklist?kind=BankAccount&search={account}");

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPhone.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
        Assert.Equal(entry.Id, Assert.Single(found!.Items).Id);

        using var scope = api.Services.CreateScope();
        var blacklist = scope.ServiceProvider.GetRequiredService<IBlacklist>();
        Assert.True(await blacklist.IsBlacklistedAsync(new BlacklistCheck(BankAccount: account)));
    }

    [Fact]
    public async Task Admins_see_a_users_status_with_full_id_numbers()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var request = Guarantor();
        await AddGuarantorAsync(rider.Http, request);

        var status = await admin.Http.GetFromJsonAsync<DueDiligenceStatusResponse>($"/api/admin/compliance/users/{rider.UserId}");
        var missing = await admin.Http.GetAsync("/api/admin/compliance/users/USR-NOPE");

        Assert.Equal(request.IdNumber, Assert.Single(status!.Guarantors).IdNumber);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task A_blacklisted_tailor_cannot_pass_KYC()
    {
        var (tailor, _, _) = await SignUpAsync(TestRoles.Tailor, phone: out var phone);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var saved = await tailor.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            "Due Diligence Couture", "Bespoke.", new TailorAddressDto("1 Marina", $"City{Guid.NewGuid():N}"[..20], "Lagos", "NG", "101001"),
            6.45, 3.39, "Standard", 7));
        var tailorId = (await saved.Content.ReadFromJsonAsync<TailorProfileResponse>())!.TailorId;
        foreach (var type in new[] { "GovernmentId", "Portfolio" })
        {
            var upload = await tailor.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
            api.Storage.CompleteUpload((await upload.Content.ReadFromJsonAsync<KycUploadResponse>())!.UploadUrl);
        }
        Assert.Equal(HttpStatusCode.OK, (await tailor.PostAsync("/api/tailors/me/kyc/submit", null)).StatusCode);
        await BlacklistAsync(admin.Http, "Phone", phone);

        var verify = await admin.Http.PostAsync($"/api/admin/tailors/{tailorId}/verify", null);

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
    }

    private const string DeviceId = "compliance-device-01";

    private HttpClient Device(string? deviceId)
    {
        var client = api.CreateAnonymousClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TailorFitApp/1.0 (Android 14)");
        if (deviceId is not null) client.DefaultRequestHeaders.Add("X-TailorFit-Device-Id", deviceId);
        return client;
    }

    private Task<(HttpClient Client, string Email, AuthResponse Auth)> SignUpAsync(string role) => SignUpAsync(role, out _);

    private Task<(HttpClient Client, string Email, AuthResponse Auth)> SignUpAsync(string role, out string phone)
    {
        phone = RandomPhone();
        return SignUpWithPhoneAsync(role, phone);
    }

    private async Task<(HttpClient Client, string Email, AuthResponse Auth)> SignUpWithPhoneAsync(string role, string phone)
    {
        var client = Device(DeviceId);
        var email = $"kyc-{Guid.NewGuid():N}@integration.test";
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, Password, "Compliance Tester", role, phone, await api.TermsForAsync(role)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", auth.Token);
        return (client, email, auth);
    }

    private static async Task<DueDiligenceStatusResponse> StatusAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<DueDiligenceStatusResponse>("/api/compliance/me"))!;

    private static async Task<GuarantorResponse> AddGuarantorAsync(HttpClient client, GuarantorRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/compliance/me/guarantors", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<GuarantorResponse>())!;
    }

    private static async Task<AdminGuarantorResponse> FindInQueueAsync(HttpClient admin, string guarantorId, int total)
    {
        for (var page = 1; (page - 1) * 50 < total; page++)
        {
            var result = await admin.GetFromJsonAsync<PagedResponse<AdminGuarantorResponse>>(
                $"/api/admin/compliance/guarantors?page={page}&pageSize=50");
            if (result!.Items.FirstOrDefault(g => g.Id == guarantorId) is { } found) return found;
        }
        throw new Xunit.Sdk.XunitException($"Guarantor {guarantorId} is not in the queue.");
    }

    private static async Task<BlacklistEntryResponse> BlacklistAsync(HttpClient admin, string kind, string value, string reason = "Fraud")
    {
        var response = await admin.PostAsJsonAsync("/api/admin/compliance/blacklist", new CreateBlacklistEntryRequest(kind, value, reason, "Ticket 42"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BlacklistEntryResponse>())!;
    }

    private static NextOfKinRequest Kin() => new("Ada Obi", "Mother", RandomPhone(), "12 Allen Avenue, Ikeja, Lagos");

    private static GuarantorRequest Guarantor() => new(
        "Chinedu Okafor", RandomPhone(), null, "4 Broad Street, Lagos Island", "Civil servant", "Uncle", "NIN",
        $"{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}");

    private static string RandomPhone() => $"+234{Random.Shared.NextInt64(7_000_000_000, 9_999_999_999)}";
}
