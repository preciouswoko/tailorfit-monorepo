using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T19: rider profile and KYC, online state gated by verification and due diligence, the 10-second location ping
/// window, and the Redis GEO contract dispatch will use.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class RiderTests(TailorFitApiFactory api)
{
    private static readonly DateOnly LicenceExpiry = new(2030, 1, 1);

    [Fact]
    public async Task A_rider_can_create_and_update_their_own_profile_and_customers_cannot_read_it()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var before = await rider.Http.GetAsync("/api/riders/me");
        var created = await PutProfileAsync(rider, Details());
        var fetched = await rider.Http.GetFromJsonAsync<RiderProfileResponse>("/api/riders/me");
        var updated = await PutProfileAsync(rider, Details(city: "Abuja"));

        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);
        Assert.Equal("Draft", created.Status);
        Assert.Equal("LSD-123-AA", created.PlateNumber);
        Assert.Empty(created.Documents);
        Assert.Equal(["LicencePhoto", "VehiclePhoto"], created.MissingDocuments);
        Assert.False(created.IsOnline);
        Assert.Equal(created.RiderId, fetched!.RiderId);
        Assert.Equal(created.RiderId, updated.RiderId);
        Assert.Equal("Abuja", updated.City);

        var privateGet = await customer.Http.GetAsync($"/api/admin/riders/{created.RiderId}");
        Assert.Equal(HttpStatusCode.Forbidden, privateGet.StatusCode);
    }

    [Fact]
    public async Task Kyc_needs_both_photos_and_both_uploads_must_finish()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var profile = await PutProfileAsync(rider, Details());

        await UploadDocumentAsync(rider, "LicencePhoto");
        var missingVehicle = await rider.Http.PostAsync("/api/riders/me/kyc/submit", null);

        await UploadDocumentAsync(rider, "VehiclePhoto");
        var pending = await SubmitAsync(rider);

        Assert.Equal(HttpStatusCode.BadRequest, missingVehicle.StatusCode);
        Assert.Contains("VehiclePhoto", await missingVehicle.Content.ReadAsStringAsync());
        Assert.Equal(profile.RiderId, pending.RiderId);
        Assert.Equal("Pending", pending.Status);
        Assert.Equal(2, pending.Documents.Count);
        Assert.Empty(pending.MissingDocuments);
    }

    [Fact]
    public async Task Admins_can_verify_or_reject_a_pending_rider_and_each_decision_is_audited()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var approvedRider = await api.CreateClientAsync(TestRoles.Rider);
        var approved = await PendingRiderAsync(approvedRider);
        var queue = await admin.Http.GetFromJsonAsync<PagedResponse<RiderReviewSummary>>(
            "/api/admin/riders?status=Pending&pageSize=50");
        var detail = await admin.Http.GetFromJsonAsync<RiderProfileResponse>($"/api/admin/riders/{approved.RiderId}");

        var verify = await admin.Http.PostAsync($"/api/admin/riders/{approved.RiderId}/verify", null);
        var verified = await verify.Content.ReadFromJsonAsync<RiderProfileResponse>();
        var verifiedAudit = await AuditAsync(AuditActions.RiderVerified, approved.RiderId);

        var rejectedRider = await api.CreateClientAsync(TestRoles.Rider);
        var rejectedPending = await PendingRiderAsync(rejectedRider);
        var reject = await admin.Http.PostAsJsonAsync(
            $"/api/admin/riders/{rejectedPending.RiderId}/reject",
            new RejectRiderRequest("The vehicle plate is not readable in the photo."));
        var rejected = await reject.Content.ReadFromJsonAsync<RiderProfileResponse>();
        var rejectedAudit = await AuditAsync(AuditActions.RiderRejected, rejectedPending.RiderId);

        Assert.Contains(queue!.Items, item => item.RiderId == approved.RiderId);
        Assert.Equal(2, detail!.Documents.Count);
        Assert.All(detail!.Documents, document => Assert.NotNull(document.DownloadUrl));
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal("Verified", verified!.Status);
        var entry = Assert.Single(verifiedAudit.Items);
        Assert.Equal(admin.UserId, entry.ActorUserId);
        Assert.Equal(AuditSubjectTypes.Rider, entry.SubjectType);

        Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
        Assert.Equal("Rejected", rejected!.Status);
        Assert.Equal("The vehicle plate is not readable in the photo.", rejected.RejectionReason);
        Assert.Contains("plate", Assert.Single(rejectedAudit.Items).Details);
    }

    [Fact]
    public async Task Going_online_is_refused_until_verified_and_due_diligence_passes()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        await PutProfileAsync(rider, Details());

        var whileDraft = await rider.Http.PostAsync("/api/riders/me/online", null);

        await UploadDocumentAsync(rider, "LicencePhoto");
        await UploadDocumentAsync(rider, "VehiclePhoto");
        var pending = await SubmitAsync(rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        (await admin.Http.PostAsync($"/api/admin/riders/{pending.RiderId}/verify", null)).EnsureSuccessStatusCode();

        var withoutGuarantors = await rider.Http.PostAsync("/api/riders/me/online", null);
        await AddGuarantorsAndVerifyOneAsync(rider);
        var online = await rider.Http.PostAsync("/api/riders/me/online", null);
        var onlineProfile = await online.Content.ReadFromJsonAsync<RiderProfileResponse>();
        var offline = await rider.Http.PostAsync("/api/riders/me/offline", null);
        var offlineProfile = await offline.Content.ReadFromJsonAsync<RiderProfileResponse>();

        Assert.Equal(HttpStatusCode.Conflict, whileDraft.StatusCode);
        Assert.Contains("not verified", await whileDraft.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, withoutGuarantors.StatusCode);
        Assert.Contains("due diligence", await withoutGuarantors.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, online.StatusCode);
        Assert.True(onlineProfile!.IsOnline);
        Assert.Equal(HttpStatusCode.OK, offline.StatusCode);
        Assert.False(offlineProfile!.IsOnline);
    }

    [Fact]
    public async Task A_verified_rider_goes_back_to_pending_when_vehicle_details_change()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var profile = await PendingRiderAsync(rider);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        (await admin.Http.PostAsync($"/api/admin/riders/{profile.RiderId}/verify", null)).EnsureSuccessStatusCode();

        var updated = await PutProfileAsync(rider, Details(plate: "ABC-999-XY"));

        Assert.Equal("Pending", updated.Status);
        Assert.False(updated.IsOnline);
        var stillPending = await rider.Http.PostAsync("/api/riders/me/online", null);
        Assert.Equal(HttpStatusCode.Conflict, stillPending.StatusCode);
    }

    [Fact]
    public async Task Location_pings_are_only_accepted_while_online_and_at_most_once_every_10_seconds()
    {
        var (rider, _) = await ReadyToGoOnlineAsync();
        var online = await rider.Http.PostAsync("/api/riders/me/online", null);
        online.EnsureSuccessStatusCode();

        var first = await rider.Http.PostAsJsonAsync(
            "/api/riders/me/location", new RiderLocationPingRequest(6.45, 3.39));
        var firstPing = await first.Content.ReadFromJsonAsync<RiderLocationPingResponse>();
        // Repeating /online while already online must not reopen the ping window.
        (await rider.Http.PostAsync("/api/riders/me/online", null)).EnsureSuccessStatusCode();
        var tooFast = await rider.Http.PostAsJsonAsync(
            "/api/riders/me/location", new RiderLocationPingRequest(6.45, 3.39));

        var offline = await rider.Http.PostAsync("/api/riders/me/offline", null);
        offline.EnsureSuccessStatusCode();
        var whileOffline = await rider.Http.PostAsJsonAsync(
            "/api/riders/me/location", new RiderLocationPingRequest(6.45, 3.39));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(firstPing!.NextPingAfterUtc > firstPing.AcceptedAtUtc);
        Assert.Equal(HttpStatusCode.TooManyRequests, tooFast.StatusCode);
        Assert.Contains("10 seconds", await tooFast.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, whileOffline.StatusCode);
    }

    [Fact]
    public async Task NearestOnline_returns_only_online_pinged_riders_nearest_first()
    {
        const double baseLatitude = 8.1234;
        const double baseLongitude = 8.5678;

        var (nearestRider, nearestProfile) = await ReadyToGoOnlineAsync("AAA-111-AA");
        var (onlineWithoutPing, onlineWithoutPingProfile) = await ReadyToGoOnlineAsync("BBB-222-BB");
        var (fartherRider, fartherProfile) = await ReadyToGoOnlineAsync("CCC-333-CC");
        var (offlineRider, offlineProfile) = await ReadyToGoOnlineAsync("DDD-444-DD");

        await GoOnlineAsync(nearestRider);
        await PingAsync(nearestRider, baseLatitude, baseLongitude);

        await GoOnlineAsync(onlineWithoutPing);

        await GoOnlineAsync(fartherRider);
        await PingAsync(fartherRider, baseLatitude + 0.01, baseLongitude);

        await GoOnlineAsync(offlineRider);
        await PingAsync(offlineRider, baseLatitude, baseLongitude);
        (await offlineRider.Http.PostAsync("/api/riders/me/offline", null)).EnsureSuccessStatusCode();

        var nearest = await api.RiderLocations.NearestOnlineAsync(baseLatitude, baseLongitude, 5, 10);
        var ours = nearest.Where(r => r.RiderId is var id
            && (id == nearestProfile.RiderId || id == onlineWithoutPingProfile.RiderId
                || id == fartherProfile.RiderId || id == offlineProfile.RiderId)).ToList();

        Assert.Equal([nearestProfile.RiderId, fartherProfile.RiderId], ours.Select(r => r.RiderId).ToList());
        Assert.DoesNotContain(nearest, r => r.RiderId == onlineWithoutPingProfile.RiderId);
        Assert.DoesNotContain(nearest, r => r.RiderId == offlineProfile.RiderId);
    }

    [Fact]
    public async Task Riders_whose_app_goes_quiet_are_taken_offline_off_the_map_and_told()
    {
        const double latitude = 9.4321;
        const double longitude = 7.6543;
        var (quietRider, quietProfile) = await ReadyToGoOnlineAsync("QQQ-555-QQ");
        var (activeRider, activeProfile) = await ReadyToGoOnlineAsync("AAA-666-AA");
        await GoOnlineAsync(quietRider);
        await PingAsync(quietRider, latitude, longitude);
        await GoOnlineAsync(activeRider);
        await PingAsync(activeRider, latitude, longitude);

        // Nothing is quiet yet: a sweep now leaves both riders online.
        await SweepAsync(DateTimeOffset.UtcNow);
        Assert.True((await MyProfileAsync(quietRider)).IsOnline);

        // Two and a half minutes later only the active rider has pinged again.
        var later = DateTimeOffset.UtcNow + RiderProfileTimeout + TimeSpan.FromSeconds(30);
        using (var scope = api.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IRiderProfileRepository>();
            var active = (await repository.FindAsync(activeProfile.RiderId))!;
            active.RecordLocation(later);
            Assert.True(await repository.TrySaveChangesAsync());
        }

        Assert.True(await SweepAsync(later) >= 1);

        Assert.False((await MyProfileAsync(quietRider)).IsOnline);
        Assert.True((await MyProfileAsync(activeRider)).IsOnline);
        var nearby = await api.RiderLocations.NearestOnlineAsync(latitude, longitude, 1, 50);
        Assert.DoesNotContain(nearby, r => r.RiderId == quietProfile.RiderId);
        Assert.Contains(nearby, r => r.RiderId == activeProfile.RiderId);
        var inbox = await quietRider.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "You're offline for now");
        Assert.Equal(HttpStatusCode.Conflict, (await quietRider.Http.PostAsJsonAsync(
            "/api/riders/me/location", new RiderLocationPingRequest(latitude, longitude))).StatusCode);

        // Going online again works as usual.
        await GoOnlineAsync(quietRider);
        Assert.True((await MyProfileAsync(quietRider)).IsOnline);
        (await activeRider.Http.PostAsync("/api/riders/me/offline", null)).EnsureSuccessStatusCode();
        (await quietRider.Http.PostAsync("/api/riders/me/offline", null)).EnsureSuccessStatusCode();
    }

    private static readonly TimeSpan RiderProfileTimeout = TailorFit.Modules.Riders.Domain.RiderProfile.PresenceTimeout;

    private async Task<int> SweepAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<RiderPresenceSweep>().RunAsync(now);
    }

    private static async Task<RiderProfileResponse> MyProfileAsync(TestUserClient rider) =>
        (await rider.Http.GetFromJsonAsync<RiderProfileResponse>("/api/riders/me"))!;

    private static SaveRiderProfileRequest Details(string plate = "LSD-123-AA", string city = "Lagos") =>
        new("Motorcycle", plate, "LIC-12345", LicenceExpiry, city, "NG");

    private async Task<RiderProfileResponse> PutProfileAsync(TestUserClient rider, SaveRiderProfileRequest request)
    {
        var response = await rider.Http.PutAsJsonAsync("/api/riders/me", request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RiderProfileResponse>())!;
    }

    private async Task UploadDocumentAsync(TestUserClient rider, string type)
    {
        var response = await rider.Http.PostAsJsonAsync(
            "/api/riders/me/documents", new RiderDocumentUploadRequest(type, "image/jpeg"));
        response.EnsureSuccessStatusCode();
        var upload = (await response.Content.ReadFromJsonAsync<RiderDocumentUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
    }

    private static async Task<RiderProfileResponse> SubmitAsync(TestUserClient rider)
    {
        var response = await rider.Http.PostAsync("/api/riders/me/kyc/submit", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<RiderProfileResponse>())!;
    }

    private async Task<RiderProfileResponse> PendingRiderAsync(
        TestUserClient rider, string plate = "LSD-123-AA", string city = "Lagos")
    {
        var profile = await PutProfileAsync(rider, Details(plate, city));
        await UploadDocumentAsync(rider, "LicencePhoto");
        await UploadDocumentAsync(rider, "VehiclePhoto");
        var pending = await SubmitAsync(rider);
        Assert.Equal(profile.RiderId, pending.RiderId);
        return pending;
    }

    private async Task<(TestUserClient Rider, RiderProfileResponse Profile)> ReadyToGoOnlineAsync(
        string plate = "LSD-123-AA")
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var pending = await PendingRiderAsync(rider, plate);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var verify = await admin.Http.PostAsync($"/api/admin/riders/{pending.RiderId}/verify", null);
        verify.EnsureSuccessStatusCode();
        var verified = (await verify.Content.ReadFromJsonAsync<RiderProfileResponse>())!;
        await AddGuarantorsAndVerifyOneAsync(rider);
        return (rider, verified);
    }

    private async Task AddGuarantorsAndVerifyOneAsync(TestUserClient rider)
    {
        var guarantorIds = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var request = new GuarantorRequest(
                $"Guarantor {i} {Guid.NewGuid():N}"[..30],
                $"+234{Random.Shared.NextInt64(1000000000, 9999999999)}",
                null,
                "12 Test Street, Lagos",
                "Engineer",
                "Friend",
                "NIN",
                $"G{Guid.NewGuid():N}"[..12].ToUpperInvariant());
            var response = await rider.Http.PostAsJsonAsync("/api/compliance/me/guarantors", request);
            response.EnsureSuccessStatusCode();
            guarantorIds.Add((await response.Content.ReadFromJsonAsync<GuarantorResponse>())!.Id);
        }

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var verify = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/guarantors/{guarantorIds[0]}/verify",
            new VerifyGuarantorRequest(true, true, true, "Contact, ID and address checked."));
        verify.EnsureSuccessStatusCode();
    }

    private static async Task GoOnlineAsync(TestUserClient rider)
    {
        var response = await rider.Http.PostAsync("/api/riders/me/online", null);
        response.EnsureSuccessStatusCode();
    }

    private static async Task PingAsync(TestUserClient rider, double latitude, double longitude)
    {
        var response = await rider.Http.PostAsJsonAsync(
            "/api/riders/me/location", new RiderLocationPingRequest(latitude, longitude));
        response.EnsureSuccessStatusCode();
    }

    private async Task<PagedResponse<AuditEntryResponse>> AuditAsync(string action, string subjectId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
            $"/api/admin/audit?action={Uri.EscapeDataString(action)}&subjectId={Uri.EscapeDataString(subjectId)}"))!;
    }
}
