using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;
using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public sealed class CustomerKycAndConfirmationsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CustomerKyc_lifecycle_submit_verify_revoke_and_edit_while_verified()
    {
        var kyc = CustomerKyc.Create("USR-1", CustomerIdType.Nin, "12345678901", Now);
        Assert.Equal(CustomerKycStatus.Draft, kyc.Status);
        Assert.Equal([CustomerKycDocumentType.IdDocument], kyc.MissingDocuments());

        kyc.AddDocument(CustomerKycDocumentType.IdDocument, "image/jpeg", Now);
        Assert.Empty(kyc.MissingDocuments());

        kyc.SubmitForVerification(Now.AddMinutes(1));
        Assert.Equal(CustomerKycStatus.Pending, kyc.Status);
        Assert.False(kyc.CanEditDetails);
        Assert.False(kyc.CanEditDocuments);

        kyc.Verify("ADM-1", "Checked on NIMC portal", Now.AddMinutes(2));
        Assert.Equal(CustomerKycStatus.Verified, kyc.Status);
        Assert.True(kyc.CanReject);
        Assert.True(kyc.CanEditDetails);

        // Revoking a verified customer KYC works and stores the reason.
        kyc.Reject("ADM-2", "ID photo mismatch on re-audit", "Flagged during audit", Now.AddMinutes(3));
        Assert.Equal(CustomerKycStatus.Rejected, kyc.Status);
        Assert.Equal("ID photo mismatch on re-audit", kyc.RejectionReason);
        Assert.True(kyc.CanEditDocuments);

        // Resubmit, verify again, then editing details while Verified resets to Draft.
        kyc.SubmitForVerification(Now.AddMinutes(4));
        kyc.Verify("ADM-1", null, Now.AddMinutes(5));
        var reset = kyc.UpdateDetails(CustomerIdType.Passport, "A12345678", Now.AddMinutes(6));
        Assert.True(reset);
        Assert.Equal(CustomerKycStatus.Draft, kyc.Status);
        Assert.Equal(CustomerIdType.Passport, kyc.IdType);
        Assert.Equal("A12345678", kyc.IdNumber);
    }

    [Fact]
    public async Task VerifyCustomerKyc_refuses_blacklisted_id_number()
    {
        var repo = new InMemoryCustomerKycRepo();
        var kyc = CustomerKyc.Create("USR-1", CustomerIdType.Nin, "99887766554", Now);
        kyc.AddDocument(CustomerKycDocumentType.IdDocument, "image/jpeg", Now);
        kyc.SubmitForVerification(Now);
        repo.Add(kyc);

        var storage = new StubObjectStorage();
        var users = new StubUserDirectory(new UserContact("USR-1", "a@b.test", "Ada", "Customer", "+2348012345678"));
        var mapper = new CustomerKycMapper(storage, users);
        var blacklist = new StubBlacklist(matches: true);
        var audit = new RecordingAuditLog();
        var notifications = new RecordingNotifications();

        var useCase = new VerifyCustomerKyc(repo, mapper, users, blacklist, notifications, audit, new FixedClock(Now));
        var result = await useCase.HandleAsync("ADM-1", kyc.Id, new VerifyCustomerKycRequest("ok"));

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Forbidden, result.Error!.Kind);
        Assert.Equal(CustomerKycStatus.Pending, kyc.Status);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task DueDiligenceAssessor_upgrades_customer_to_Verified_when_kyc_is_verified()
    {
        var user = new UserContact("USR-1", "c@example.com", "Chidi", "Customer", "+2348012345678");
        var kinRepo = new StubNextOfKinRepo(NextOfKin.Create("USR-1", "Ngozi", "Sister", "+2348099999999", "1 Lagos Rd", Now));
        var guarantorRepo = new StubGuarantorRepo();
        var kycRepo = new InMemoryCustomerKycRepo();
        var assessor = new DueDiligenceAssessor(kinRepo, guarantorRepo, kycRepo, new StubTailorDirectory(), new StubUserDirectory(user));

        var before = await assessor.AssessAsync(user, maskIdNumbers: true);
        Assert.Equal(DueDiligenceLevels.Basic, before.Level);
        Assert.Contains("Verify your identity (KYC).", before.Missing);

        var kyc = CustomerKyc.Create("USR-1", CustomerIdType.Bvn, "22334455667", Now);
        kyc.AddDocument(CustomerKycDocumentType.IdDocument, "application/pdf", Now);
        kyc.SubmitForVerification(Now);
        kyc.Verify("ADM-1", null, Now);
        kycRepo.Add(kyc);

        var verified = await assessor.AssessAsync(user, maskIdNumbers: true);
        Assert.Equal(DueDiligenceLevels.Verified, verified.Level);
        Assert.Empty(verified.Missing);

        kyc.Reject("ADM-1", "Expired document", null, Now.AddHours(1));
        var revoked = await assessor.AssessAsync(user, maskIdNumbers: true);
        Assert.Equal(DueDiligenceLevels.Basic, revoked.Level);
    }

    [Fact]
    public void TailorProfile_and_Guarantor_allow_revoking_Verified_records()
    {
        var tailor = TailorProfile.Create(
            "USR-T",
            new TailorDetails(
                "Studio A", null, new TailorAddress("1 Main", "Lagos", "LA", "NG", null),
                new TailorFit.Modules.Tailors.Domain.GeoPoint(6.5, 3.4), PriceBand.Standard, 7, new SocialHandles(null, null, null, null, null)),
            Now);
        tailor.AddKycDocument(KycDocumentType.GovernmentId, "application/pdf", Now);
        tailor.AddKycDocument(KycDocumentType.Portfolio, "application/pdf", Now);
        tailor.SubmitForVerification(Now);
        tailor.Verify(Now);

        Assert.True(tailor.CanReject);
        tailor.Reject("Expired CAC certificate", Now.AddDays(1));
        Assert.Equal(VerificationStatus.Rejected, tailor.Status);
        Assert.Equal("Expired CAC certificate", tailor.RejectionReason);

        var (details, err) = Guarantor.Validate("Bola", "+2348011112222", null, "2 Ikoyi", "Lawyer", "Uncle", "NIN", "12345678901");
        Assert.Null(err);
        var guarantor = Guarantor.Add("USR-R", 1, details!, Now);
        guarantor.Verify("ADM-1", "All checked", Now);
        Assert.True(guarantor.CanReject);

        guarantor.Reject("ADM-2", "Guarantor withdrew consent", "Called back", Now.AddDays(1));
        Assert.Equal(GuarantorStatus.Rejected, guarantor.Status);
        Assert.False(guarantor.ContactChecked);
        Assert.False(guarantor.IdChecked);
        Assert.False(guarantor.AddressChecked);
        Assert.Equal("Guarantor withdrew consent", guarantor.RejectionReason);
    }

    [Fact]
    public async Task RejectRider_revoking_online_verified_rider_takes_them_offline_and_clears_location()
    {
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var rider = RiderProfile.Create(
            "USR-R",
            new RiderDetails(VehicleType.Motorcycle, "LSD-123-AA", "LIC-99999", today.AddYears(1), "Lagos", "NG"),
            Now);
        rider.AddDocument(RiderDocumentType.LicencePhoto, "image/jpeg", Now);
        rider.AddDocument(RiderDocumentType.VehiclePhoto, "image/jpeg", Now);
        rider.SubmitForVerification(Now, today);
        rider.Verify(Now);
        rider.GoOnline(Now, today);
        Assert.True(rider.IsOnline);

        var repo = new InMemoryRiderRepo(rider);
        var locations = new RecordingRiderLocations();
        var audit = new RecordingAuditLog();
        var notifications = new RecordingNotifications();
        var mapper = new RiderMapper(new StubObjectStorage());

        var useCase = new RejectRider(repo, locations, mapper, notifications, audit, new FixedClock(Now.AddMinutes(5)));
        var result = await useCase.HandleAsync("ADM-1", rider.Id, new RejectRiderRequest("Plate photo forged"));

        Assert.True(result.IsSuccess);
        Assert.Equal("Rejected", result.Value!.Status);
        Assert.False(result.Value.IsOnline);
        Assert.False(rider.IsOnline);
        Assert.Contains(rider.Id, locations.RemovedRiderIds);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.RiderRejected && e.Details.Contains("revoked verification"));
    }

    [Fact]
    public async Task KycConfirmationAttachments_validate_upload_list_and_delete_storage_first()
    {
        var (badSpec, badErr) = KycConfirmationAttachment.Validate("Unknown", "CKY-1", "image/jpeg", "slip.jpg", null);
        Assert.Null(badSpec);
        Assert.NotNull(badErr);

        var (badTypeSpec, badTypeErr) = KycConfirmationAttachment.Validate("Customer", "CKY-1", "application/zip", "slip.zip", null);
        Assert.Null(badTypeSpec);
        Assert.NotNull(badTypeErr);

        var repo = new InMemoryConfirmationRepo();
        var storage = new StubObjectStorage();
        var audit = new RecordingAuditLog();
        var clock = new FixedClock(Now);

        var requestUpload = new RequestKycConfirmationUpload(repo, storage, audit, clock);
        var uploadResult = await requestUpload.HandleAsync(
            "ADM-1",
            new RequestKycConfirmationUploadRequest("Tailor", "TLR-123", "application/pdf", "../folder/cac-check.pdf", "Verified on CAC portal"));

        Assert.True(uploadResult.IsSuccess);
        Assert.NotEmpty(uploadResult.Value!.UploadUrl);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.KycConfirmationUploaded && e.Details.Contains("cac-check.pdf"));

        var list = new ListKycConfirmations(repo, storage);
        var listed = await list.HandleAsync("Tailor", "TLR-123");
        Assert.True(listed.IsSuccess);
        var item = Assert.Single(listed.Value!);
        Assert.Equal("cac-check.pdf", item.FileName);
        Assert.Equal("Verified on CAC portal", item.Note);
        Assert.NotNull(item.DownloadUrl);

        var delete = new DeleteKycConfirmation(repo, storage, audit);
        var deleted = await delete.HandleAsync("ADM-1", item.AttachmentId);
        Assert.True(deleted.IsSuccess);
        Assert.Single(storage.DeletedKeys);
        Assert.StartsWith("kyc-confirmations/tailor/TLR-123/", storage.DeletedKeys[0]);
        Assert.Empty((await list.HandleAsync("Tailor", "TLR-123")).Value!);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.KycConfirmationRemoved);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubObjectStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public List<string> DeletedKeys { get; } = [];
        public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) => $"https://r2.test/put/{objectKey}";
        public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) => $"https://r2.test/get/{objectKey}?exp={expiresMinutes}";
        public Task<bool> ExistsAsync(string objectKey, CancellationToken ct) => Task.FromResult(true);
        public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
        {
            DeletedKeys.AddRange(objectKeys);
            return Task.FromResult(objectKeys.Count);
        }
    }

    private sealed class StubUserDirectory(UserContact contact) : IUserDirectory
    {
        public Task<string?> GetEmailAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<string?>(contact.UserId == userId ? contact.Email : null);
        public Task<UserContact?> GetContactAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<UserContact?>(contact.UserId == userId ? contact : null);
        public Task<string?> GetRoleAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<string?>(contact.UserId == userId ? contact.Role : null);
        public Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
        public Task<UserRoleCounts> CountByRoleAsync(CancellationToken ct = default) =>
            Task.FromResult(new UserRoleCounts(1, 0, 0, 0));
        public Task<IReadOnlyList<UserContact>> GetContactsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UserContact>>(userIds.Contains(contact.UserId) ? [contact] : []);
        public Task<IReadOnlyList<string>> SearchUserIdsAsync(string term, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class StubBlacklist(bool matches) : IBlacklist
    {
        public Task<bool> IsBlacklistedAsync(BlacklistCheck check, CancellationToken ct = default) => Task.FromResult(matches);
    }

    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<(string Actor, string Action, string SubjectType, string SubjectId, string Details)> Entries { get; } = [];
        public Task RecordAsync(string actorUserId, string action, string subjectType, string subjectId, string? details, CancellationToken ct = default)
        {
            Entries.Add((actorUserId, action, subjectType, subjectId, details ?? string.Empty));
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingNotifications : INotificationPublisher
    {
        public Task NotifyRoleAsync(string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class InMemoryCustomerKycRepo : ICustomerKycRepository
    {
        private readonly List<CustomerKyc> _items = [];
        public Task<CustomerKyc?> FindByUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(k => k.UserId == userId));
        public Task<CustomerKyc?> FindAsync(string kycId, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(k => k.Id == kycId));
        public Task<PagedResponse<CustomerKyc>> ListByStatusAsync(CustomerKycStatus status, PageRequest page, CancellationToken ct = default)
        {
            var filtered = _items.Where(k => k.Status == status).ToList();
            return Task.FromResult(new PagedResponse<CustomerKyc>(filtered.Skip(page.Skip).Take(page.PageSize).ToList(), page.Page, page.PageSize, filtered.Count));
        }
        public void Add(CustomerKyc kyc) => _items.Add(kyc);
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class InMemoryConfirmationRepo : IKycConfirmationAttachmentRepository
    {
        private readonly List<KycConfirmationAttachment> _items = [];
        public Task<IReadOnlyList<KycConfirmationAttachment>> ListAsync(KycConfirmationSubjectType subjectType, string subjectId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<KycConfirmationAttachment>>(_items.Where(a => a.SubjectType == subjectType && a.SubjectId == subjectId).ToList());
        public Task<KycConfirmationAttachment?> FindAsync(string attachmentId, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(a => a.Id == attachmentId));
        public void Add(KycConfirmationAttachment attachment) => _items.Add(attachment);
        public void Remove(KycConfirmationAttachment attachment) => _items.Remove(attachment);
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubNextOfKinRepo(NextOfKin? kin) : INextOfKinRepository
    {
        public Task<NextOfKin?> FindAsync(string userId, CancellationToken ct = default) => Task.FromResult(kin);
        public void Add(NextOfKin nextOfKin) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubGuarantorRepo : IGuarantorRepository
    {
        public Task<IReadOnlyList<Guarantor>> ListForUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Guarantor>>([]);
        public Task<Guarantor?> FindAsync(string guarantorId, CancellationToken ct = default) => Task.FromResult<Guarantor?>(null);
        public Task<PagedResponse<Guarantor>> ListByStatusAsync(GuarantorStatus status, PageRequest page, CancellationToken ct = default) =>
            Task.FromResult(new PagedResponse<Guarantor>([], page.Page, page.PageSize, 0));
        public void Add(Guarantor guarantor) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubTailorDirectory : Modules.Tailors.Contracts.ITailorDirectory
    {
        public Task<Modules.Tailors.Contracts.TailorReference?> FindByUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<Modules.Tailors.Contracts.TailorReference?>(null);
        public Task<IReadOnlyDictionary<string, Modules.Tailors.Contracts.TailorReference>> FindByIdsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, Modules.Tailors.Contracts.TailorReference>>(new Dictionary<string, Modules.Tailors.Contracts.TailorReference>());
        public Task<IReadOnlyDictionary<string, string>> GetCoverPhotoUrlsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        public Task<Modules.Tailors.Contracts.TailorLocation?> FindLocationAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<Modules.Tailors.Contracts.TailorLocation?>(null);
        public Task<int> CountPendingVerificationAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task<bool> IsBlacklistedAsync(string userId, CancellationToken ct = default) => Task.FromResult(false);
    }

    private sealed class InMemoryRiderRepo(RiderProfile profile) : IRiderProfileRepository
    {
        public Task<RiderProfile?> FindByUserAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<RiderProfile?>(profile.UserId == userId ? profile : null);
        public Task<RiderProfile?> FindAsync(string riderId, CancellationToken ct = default) =>
            Task.FromResult<RiderProfile?>(profile.Id == riderId ? profile : null);
        public Task<(IReadOnlyList<RiderProfile> Items, int Total)> SearchAsync(RiderSearch search, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<RiderProfile>, int)>(([], 0));
        public Task<IReadOnlyList<RiderProfile>> FindQuietOnlineAsync(DateTimeOffset seenBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<RiderProfile>>([]);
        public void Add(RiderProfile p) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class RecordingRiderLocations : IRiderLocations
    {
        public bool IsAvailable => true;
        public List<string> RemovedRiderIds { get; } = [];
        public Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default) => Task.CompletedTask;
        public Task RemoveAsync(string riderId, CancellationToken ct = default)
        {
            RemovedRiderIds.Add(riderId);
            return Task.CompletedTask;
        }
        public Task<TailorFit.Modules.Riders.Contracts.GeoPoint?> FindAsync(string riderId, CancellationToken ct = default) =>
            Task.FromResult<TailorFit.Modules.Riders.Contracts.GeoPoint?>(null);
        public Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NearbyRider>>([]);
    }
}
