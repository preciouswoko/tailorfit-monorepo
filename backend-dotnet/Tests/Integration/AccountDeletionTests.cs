using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Riders.Domain;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Tailors.Domain;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T41b: users delete their own account from the app, and the sweep erases it after the cooling-off period.</summary>
[Collection(IntegrationCollection.Name)]
public class AccountDeletionTests(TailorFitApiFactory api)
{
    private const string Path = "/api/users/me/deletion";
    private static readonly TimeSpan PastCoolingOff = TimeSpan.FromDays(15);

    private static RequestAccountDeletionRequest Confirmed => new(TailorFitApiFactory.UserPassword, "delete");

    [Fact]
    public async Task Deletion_needs_the_password_and_the_word_DELETE_and_can_be_cancelled()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var wrongPassword = await customer.Http.PostAsJsonAsync(Path, new RequestAccountDeletionRequest("not-it", "DELETE"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        var noConfirmation = await customer.Http.PostAsJsonAsync(Path, new RequestAccountDeletionRequest(TailorFitApiFactory.UserPassword, null));
        Assert.Equal(HttpStatusCode.BadRequest, noConfirmation.StatusCode);
        Assert.Equal(AccountDeletionStatuses.None, (await StatusAsync(customer)).Status);

        var requested = await customer.Http.PostAsJsonAsync(Path, Confirmed);
        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        var status = (await requested.Content.ReadFromJsonAsync<AccountDeletionStatusResponse>())!;
        Assert.Equal(AccountDeletionStatuses.Scheduled, status.Status);
        Assert.Equal(14, status.CoolingOffDays);
        Assert.InRange(status.ScheduledForUtc!.Value, DateTimeOffset.UtcNow.AddDays(13.9), DateTimeOffset.UtcNow.AddDays(14.1));
        Assert.Empty(status.Blockers);

        // Asking again keeps the first date.
        var again = await (await customer.Http.PostAsJsonAsync(Path, Confirmed)).Content.ReadFromJsonAsync<AccountDeletionStatusResponse>();
        Assert.InRange(again!.ScheduledForUtc!.Value, status.ScheduledForUtc.Value.AddMilliseconds(-1), status.ScheduledForUtc.Value.AddMilliseconds(1));

        Assert.Equal(HttpStatusCode.NoContent, (await customer.Http.DeleteAsync(Path)).StatusCode);
        Assert.Equal(AccountDeletionStatuses.None, (await StatusAsync(customer)).Status);

        var events = await customer.Http.GetStringAsync("/api/security/me/events");
        Assert.Contains(SecurityEventTypes.DeletionRequested, events);
        Assert.Contains(SecurityEventTypes.DeletionCancelled, events);

        // A cancelled request is never erased.
        await SweepAsync(DateTimeOffset.UtcNow + PastCoolingOff);
        using var scope = api.Services.CreateScope();
        var user = await Db(scope).Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId);
        Assert.False(user.IsDeleted);
    }

    [Fact]
    public async Task An_open_order_or_support_ticket_blocks_deletion_until_it_is_finished()
    {
        var (tailor, design) = await PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var order = await PlaceOrderAsync(customer, design.DesignId);

        var blocked = await customer.Http.PostAsJsonAsync(Path, Confirmed);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains(AccountDeletionBlockerCodes.OpenOrders, (await StatusAsync(customer)).Blockers.Select(b => b.Code));
        Assert.Contains(AccountDeletionBlockerCodes.OpenOrders, (await StatusAsync(tailor)).Blockers.Select(b => b.Code));

        var cancelled = await customer.Http.PostAsJsonAsync($"/api/orders/{order.OrderId}/transitions",
            new OrderTransitionRequest("Cancelled", "Changed my mind", null));
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Empty((await StatusAsync(customer)).Blockers);

        var ticket = await customer.Http.PostAsJsonAsync("/api/support/tickets", new CreateTicketRequest(null, "Question", "Before I go."));
        Assert.True(ticket.IsSuccessStatusCode);
        var status = await StatusAsync(customer);
        Assert.Equal(AccountDeletionBlockerCodes.OpenSupportTickets, Assert.Single(status.Blockers).Code);
        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);
    }

    [Fact]
    public async Task A_blocker_that_appears_during_the_cooling_off_period_makes_the_sweep_wait()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);
        Assert.True((await customer.Http.PostAsJsonAsync("/api/support/tickets", new CreateTicketRequest(null, "Wait", "One more thing."))).IsSuccessStatusCode);

        await SweepAsync(DateTimeOffset.UtcNow + PastCoolingOff);

        using var scope = api.Services.CreateScope();
        var user = await Db(scope).Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId);
        Assert.False(user.IsDeleted);
        Assert.True(user.IsDeletionPending);
    }

    [Fact]
    public async Task The_sweep_erases_a_customer_but_keeps_their_orders_without_personal_details()
    {
        var (_, design) = await PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var email = (await customer.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;
        await customer.GrantBodyScanConsentAsync();
        var order = await PlaceOrderAsync(customer, design.DesignId);
        await customer.Http.PostAsJsonAsync($"/api/orders/{order.OrderId}/transitions", new OrderTransitionRequest("Cancelled", "No longer needed", null));
        await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new TailorFit.Modules.Dispatch.Contracts.HandoverPinSettingRequest(false));

        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);
        var inbox = await customer.Http.GetStringAsync("/api/notifications/me");
        Assert.Contains("will be deleted", inbox);

        // Nothing happens before the cooling-off period ends.
        await SweepAsync(DateTimeOffset.UtcNow.AddDays(13));
        await using (var early = api.Services.CreateAsyncScope())
            Assert.False((await Db(early).Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId)).IsDeleted);

        await SweepAsync(DateTimeOffset.UtcNow + PastCoolingOff);

        await using var scope = api.Services.CreateAsyncScope();
        var db = Db(scope);
        var user = await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId);
        Assert.True(user.IsDeleted);
        Assert.Equal(User.DeletedEmailFor(customer.UserId), user.Email);
        Assert.Equal(User.DeletedName, user.FullName);
        Assert.Null(user.PhoneNumber);

        Assert.False(await db.Set<RefreshToken>().AnyAsync(t => t.UserId == customer.UserId));
        Assert.False(await db.Set<SecurityEvent>().AnyAsync(e => e.UserId == customer.UserId));
        Assert.All(await db.Set<ConsentRecord>().AsNoTracking().Where(c => c.UserId == customer.UserId).ToListAsync(),
            c => Assert.NotNull(c.WithdrawnAtUtc));
        Assert.False(await db.Set<MeasurementSet>().AnyAsync(s => s.OwnerUserId == customer.UserId));
        Assert.False(await db.Set<TailorFit.Modules.Notification.Domain.NotificationRecord>().AnyAsync(n => n.UserId == customer.UserId));
        Assert.False(await db.Set<TailorFit.Modules.Dispatch.Domain.CustomerHandoverSettings>().AnyAsync(s => s.CustomerUserId == customer.UserId));

        var kept = await db.Set<Order>().AsNoTracking().SingleAsync(o => o.Id == order.OrderId);
        Assert.Equal(OrderAddress.Removed, kept.DeliveryAddress!.Line);
        Assert.Equal(string.Empty, kept.DeliveryAddress.PhoneNumber);
        Assert.Null(kept.DeliveryAddress.Latitude);
        Assert.Equal("Lekki", kept.DeliveryAddress.City);
        Assert.Null(kept.Notes);

        // The old sign-in no longer works, and the address is free to sign up again.
        var login = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TailorFitApiFactory.UserPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        Assert.Contains(api.Emails.SentTo(email), e => e.Subject.Contains("has been deleted"));
        var again = await api.CreateAnonymousClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, TailorFitApiFactory.UserPassword, "Back Again", TestRoles.Customer, null, await api.TermsForAsync(TestRoles.Customer)));
        Assert.True(again.IsSuccessStatusCode, await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_tailors_shop_is_closed_at_once_and_their_identity_documents_go_after_two_years()
    {
        var (tailor, design) = await PublishedDesignAsync(api, 20_000_00);
        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);
        await tailor.Http.PutAsJsonAsync("/api/compliance/me/next-of-kin", new NextOfKinRequest("Ada Obi", "Sister", "+2348099990000", "4 Allen Avenue, Ikeja"));

        var erasedAt = DateTimeOffset.UtcNow + PastCoolingOff;
        await SweepAsync(erasedAt);

        string[] kycKeys;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            var profile = await db.Set<TailorProfile>().AsNoTracking().Include(p => p.KycDocuments).SingleAsync(p => p.UserId == tailor.UserId);
            Assert.Equal(VerificationStatus.Rejected, profile.Status);
            Assert.Equal(TailorProfile.ClosedBusinessName, profile.BusinessName);
            Assert.Empty(profile.AddressLine);
            Assert.NotEmpty(profile.KycDocuments);
            kycKeys = profile.KycDocuments.Select(d => d.ObjectKey).ToArray();
            Assert.Equal(DesignStatus.Archived, (await db.Set<Design>().AsNoTracking().SingleAsync(d => d.Id == design.DesignId)).Status);
            Assert.True(await db.Set<NextOfKin>().AnyAsync(n => n.UserId == tailor.UserId));
        }
        var catalogue = await (await api.CreateClientAsync(TestRoles.Customer)).Http.GetAsync($"/api/designs/{design.DesignId}");
        Assert.Equal(HttpStatusCode.NotFound, catalogue.StatusCode);

        // Not yet two years.
        await SweepAsync(erasedAt + AccountDeletionOptions.DefaultRetainedFor - TimeSpan.FromDays(1));
        Assert.DoesNotContain(kycKeys[0], api.Storage.DeletedKeys);

        await SweepAsync(erasedAt + AccountDeletionOptions.DefaultRetainedFor + TimeSpan.FromDays(1));
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            Assert.False(await db.Set<TailorFit.Modules.Tailors.Domain.KycDocument>().AnyAsync(d => kycKeys.Contains(d.ObjectKey)));
            Assert.False(await db.Set<NextOfKin>().AnyAsync(n => n.UserId == tailor.UserId));
            Assert.NotNull((await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == tailor.UserId)).RetainedRecordsPurgedAtUtc);
        }
        Assert.All(kycKeys, key => Assert.Contains(key, api.Storage.DeletedKeys));
    }

    [Fact]
    public async Task A_rider_is_closed_and_their_plate_and_licence_go_after_two_years()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var saved = await rider.Http.PutAsJsonAsync("/api/riders/me", new
        {
            vehicleType = "Motorcycle", plateNumber = "LSD-123-AA", licenceNumber = "LIC-12345", licenceExpiry = "2030-01-01",
            city = "Lagos", countryCode = "NG"
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rider.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);

        var erasedAt = DateTimeOffset.UtcNow + PastCoolingOff;
        await SweepAsync(erasedAt);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var profile = await Db(scope).Set<RiderProfile>().AsNoTracking().SingleAsync(p => p.UserId == rider.UserId);
            Assert.Equal(RiderVerificationStatus.Rejected, profile.Status);
            Assert.False(profile.IsOnline);
            Assert.Equal("LSD-123-AA", profile.PlateNumber);
        }

        await SweepAsync(erasedAt + AccountDeletionOptions.DefaultRetainedFor + TimeSpan.FromDays(1));
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var profile = await Db(scope).Set<RiderProfile>().AsNoTracking().SingleAsync(p => p.UserId == rider.UserId);
            Assert.Empty(profile.PlateNumber);
            Assert.Empty(profile.LicenceNumber);
        }
    }

    [Fact]
    public async Task Customer_kyc_and_admin_confirmation_files_are_kept_two_years_then_purged()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var kyc = (await (await customer.Http.PutAsJsonAsync("/api/compliance/me/kyc", new SaveCustomerKycRequest("Nin", "12345678901")))
            .Content.ReadFromJsonAsync<CustomerKycResponse>())!;
        var upload = (await (await customer.Http.PostAsJsonAsync("/api/compliance/me/kyc/documents",
            new CustomerKycDocumentUploadRequest("IdDocument", "image/jpeg"))).Content.ReadFromJsonAsync<CustomerKycDocumentUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
        var confirmation = (await (await admin.Http.PostAsJsonAsync("/api/admin/compliance/kyc-confirmations",
                new RequestKycConfirmationUploadRequest("Customer", kyc.KycId, "application/pdf", "nimc-slip.pdf", null)))
            .Content.ReadFromJsonAsync<KycConfirmationUploadResponse>())!;
        api.Storage.CompleteUpload(confirmation.UploadUrl);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);

        var erasedAt = DateTimeOffset.UtcNow + PastCoolingOff;
        await SweepAsync(erasedAt);
        string[] keys;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            var kept = await db.Set<CustomerKyc>().AsNoTracking().Include(k => k.Documents).SingleAsync(k => k.Id == kyc.KycId);
            var attachments = await db.Set<KycConfirmationAttachment>().AsNoTracking().Where(a => a.SubjectId == kyc.KycId).ToListAsync();
            Assert.Single(attachments);
            keys = kept.Documents.Select(d => d.ObjectKey).Concat(attachments.Select(a => a.ObjectKey)).ToArray();
        }

        await SweepAsync(erasedAt + AccountDeletionOptions.DefaultRetainedFor + TimeSpan.FromDays(1));
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            Assert.False(await db.Set<CustomerKyc>().AnyAsync(k => k.Id == kyc.KycId));
            Assert.False(await db.Set<KycConfirmationAttachment>().AnyAsync(a => a.SubjectId == kyc.KycId));
        }
        Assert.Equal(2, keys.Length);
        Assert.All(keys, key => Assert.Contains(key, api.Storage.DeletedKeys));
    }

    [Fact]
    public async Task An_account_stays_due_until_its_profile_photo_is_really_deleted()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var upload = await customer.Http.PostAsJsonAsync("/api/users/me/photo", new ProfilePhotoUploadRequest("image/jpeg"));
        var photo = (await upload.Content.ReadFromJsonAsync<ProfilePhotoUploadResponse>())!;
        api.Storage.CompleteUpload(photo.UploadUrl);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync(Path, Confirmed)).StatusCode);

        api.Storage.FailDeletesUnder = $"profiles/{customer.UserId}/";
        try
        {
            await SweepAsync(DateTimeOffset.UtcNow + PastCoolingOff);
        }
        finally
        {
            api.Storage.FailDeletesUnder = null;
        }
        await using (var during = api.Services.CreateAsyncScope())
        {
            var waiting = await Db(during).Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId);
            Assert.False(waiting.IsDeleted);
            Assert.Equal(photo.ObjectKey, waiting.ProfilePhotoObjectKey);
        }

        await SweepAsync(DateTimeOffset.UtcNow + PastCoolingOff);
        await using var scope = api.Services.CreateAsyncScope();
        var user = await Db(scope).Set<User>().AsNoTracking().SingleAsync(u => u.Id == customer.UserId);
        Assert.True(user.IsDeleted);
        Assert.Contains(photo.ObjectKey, api.Storage.DeletedKeys);
    }

    private async Task<AccountDeletionStatusResponse> StatusAsync(TestUserClient user) =>
        (await user.Http.GetFromJsonAsync<AccountDeletionStatusResponse>(Path))!;

    private async Task<OrderDetailResponse> PlaceOrderAsync(TestUserClient customer, string designId)
    {
        var address = new OrderAddressDto("12 Admiralty Way", "Lekki", null, "NG", null, "+2348012345678", "Blue gate", 6.4474, 3.4720);
        var response = await customer.Http.PostAsJsonAsync("/api/orders",
            new PlaceOrderRequest(designId, await MeasurementVersionAsync(customer), address, address with { Line = "Fabric market" }, "Slim fit please", AcceptCancellationTerms: true));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
    }

    private async Task SweepAsync(DateTimeOffset now)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AccountDeletionSweep>().RunAsync(now);
    }

    private static TailorFitDbContext Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
}
