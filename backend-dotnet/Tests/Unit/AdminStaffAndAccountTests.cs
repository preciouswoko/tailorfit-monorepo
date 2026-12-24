using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class AdminStaffAndAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Legacy_null_admin_permissions_resolve_to_full_super_admin()
    {
        var effective = AdminPermissions.ResolveEffective(null);

        Assert.True(AdminPermissions.IsSuperAdmin(null));
        Assert.Equal(AdminPermissions.AllKeys.Count, effective.Count);
        Assert.Contains(AdminPermissions.SuperAdmin, effective);
        Assert.Contains(AdminPermissions.Finance, effective);
    }

    [Fact]
    public void Scoped_admin_permissions_are_normalized_and_never_include_super_admin()
    {
        var stored = AdminPermissions.NormalizeForStorage(["SUPPORT", "users_kyc", "support"]);
        Assert.Equal("users_kyc,support", stored);

        var effective = AdminPermissions.ResolveEffective(stored);
        Assert.Equal(["users_kyc", "support"], effective);
        Assert.False(AdminPermissions.IsSuperAdmin(stored));

        Assert.Null(AdminPermissions.NormalizeForStorage([]));
        Assert.Null(AdminPermissions.NormalizeForStorage(["not_a_real_perm"]));
        Assert.Equal(AdminPermissions.SuperAdmin, AdminPermissions.NormalizeForStorage(["support", "super_admin"]));
    }

    private static IAccessTokenIssuer BuildTokenIssuer(TimeProvider clock)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["JWT_SECRET"] = new string('k', 48) })
            .Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(config)
            .AddSingleton<TimeProvider>(clock);
        services.AddIdentityModule(config, new StubEnv());
        return services.BuildServiceProvider().GetRequiredService<IAccessTokenIssuer>();
    }

    [Fact]
    public void Jwt_issuer_adds_permission_claims_only_for_admins()
    {
        var issuer = BuildTokenIssuer(new FixedClock(Now));

        var scopedAdmin = User.Create("ops@tailorfit.test", "Ops Staff", Roles.Admin);
        scopedAdmin.SetAdminPermissions("orders,support");
        var adminJwt = new JwtSecurityTokenHandler().ReadJwtToken(issuer.Issue(scopedAdmin).Token);
        var adminPerms = adminJwt.Claims.Where(c => c.Type == AdminPermissions.ClaimType).Select(c => c.Value).ToList();
        Assert.Equal(["orders", "support"], adminPerms);

        var legacyAdmin = User.Create("founder@tailorfit.test", "Founder", Roles.Admin);
        var legacyJwt = new JwtSecurityTokenHandler().ReadJwtToken(issuer.Issue(legacyAdmin).Token);
        Assert.Contains(legacyJwt.Claims, c => c.Type == AdminPermissions.ClaimType && c.Value == AdminPermissions.SuperAdmin);

        var customer = User.Create("cust@tailorfit.test", "Customer", Roles.Customer);
        var custJwt = new JwtSecurityTokenHandler().ReadJwtToken(issuer.Issue(customer).Token);
        Assert.DoesNotContain(custJwt.Claims, c => c.Type == AdminPermissions.ClaimType);
    }

    [Fact]
    public async Task ChangePassword_updates_hash_clears_must_change_revokes_old_tokens_and_issues_fresh_session()
    {
        var users = new InMemoryUsers();
        var tokens = new InMemoryRefreshTokens();
        var hasher = new SimpleHasher();
        var clock = new FixedClock(Now);
        var issuer = BuildTokenIssuer(clock);
        var sessions = new SessionIssuer(issuer, tokens, clock);

        var admin = User.Create("admin@tailorfit.test", "Admin", Roles.Admin);
        admin.SetPasswordHash(hasher.Hash(admin, "TempPass123!"));
        admin.RequirePasswordChange();
        await users.AddAsync(admin);

        var useCase = new ChangePassword(users, tokens, hasher, Unthrottled(clock), sessions, new NeverBlacklisted(), clock);

        var badCurrent = await useCase.HandleAsync(
            admin.Id,
            new ChangePasswordRequest("WrongPass!", "BrandNewPass123!"),
            new ClientOrigin(null, null, "dev-1", null, null));
        Assert.False(badCurrent.IsSuccess);

        var result = await useCase.HandleAsync(
            admin.Id,
            new ChangePasswordRequest("TempPass123!", "BrandNewPass123!"),
            new ClientOrigin(null, null, "dev-1", null, null));

        Assert.True(result.IsSuccess);
        Assert.False(admin.MustChangePassword);
        Assert.True(hasher.Verify(admin, "BrandNewPass123!"));
        Assert.Equal(1, tokens.RevokedAllCalls);
        Assert.NotEmpty(result.Value!.Token);
        Assert.NotEmpty(result.Value!.RefreshToken);
    }

    [Fact]
    public async Task ChangePassword_gives_a_suspended_admin_no_new_session()
    {
        var users = new InMemoryUsers();
        var tokens = new InMemoryRefreshTokens();
        var hasher = new SimpleHasher();
        var clock = new FixedClock(Now);
        var sessions = new SessionIssuer(BuildTokenIssuer(clock), tokens, clock);
        var admin = User.Create("admin@tailorfit.test", "Admin", Roles.Admin);
        admin.SetPasswordHash(hasher.Hash(admin, "TempPass123!"));
        admin.Suspend(Now);
        await users.AddAsync(admin);

        var result = await new ChangePassword(users, tokens, hasher, Unthrottled(clock), sessions, new NeverBlacklisted(), clock).HandleAsync(
            admin.Id,
            new ChangePasswordRequest("TempPass123!", "BrandNewPass123!"),
            new ClientOrigin(null, null, "dev-1", null, null));

        Assert.Equal(ErrorKind.Forbidden, result.Error!.Kind);
        Assert.True(hasher.Verify(admin, "TempPass123!"));
    }

    [Fact]
    public async Task UpdateMyProfile_updates_and_clears_job_title_and_department()
    {
        var users = new InMemoryUsers();
        var consents = new EmptyConsents();
        var admin = User.Create("admin@tailorfit.test", "Admin", Roles.Admin);
        await users.AddAsync(admin);

        var useCase = new UpdateMyProfile(users, consents, new NeverBlacklisted());
        var updated = await useCase.HandleAsync(
            admin.Id,
            new UpdateProfileRequest("Precious Woko", "+2348012345678", "Founder & CEO", "Executive"));

        Assert.True(updated.IsSuccess);
        Assert.Equal("Precious Woko", updated.Value!.FullName);
        Assert.Equal("+2348012345678", updated.Value.PhoneNumber);
        Assert.Equal("Founder & CEO", updated.Value.JobTitle);
        Assert.Equal("Executive", updated.Value.Department);
        Assert.Contains(AdminPermissions.SuperAdmin, updated.Value.AdminPermissions!);

        var cleared = await useCase.HandleAsync(admin.Id, new UpdateProfileRequest(null, null, "", ""));
        Assert.True(cleared.IsSuccess);
        Assert.Null(cleared.Value!.JobTitle);
        Assert.Null(cleared.Value.Department);
    }

    [Fact]
    public async Task Profile_updates_and_photo_changes_increment_count_and_record_field_diffs()
    {
        var users = new InMemoryUsers();
        var consents = new EmptyConsents();
        var logs = new InMemoryProfileChangeLogs();
        var storage = new StubObjectStorage();
        var clock = new FixedClock(Now);
        var customer = User.Create("ada@tailorfit.test", "Ada Okafor", Roles.Customer, "+2348011112222");
        await users.AddAsync(customer);

        var update = new UpdateMyProfile(users, consents, new NeverBlacklisted(), logs, storage, clock);

        // No-op save with identical values should not bump count or log entries.
        var noop = await update.HandleAsync(customer.Id, new UpdateProfileRequest("Ada Okafor", "+2348011112222"));
        Assert.True(noop.IsSuccess);
        Assert.Equal(0, noop.Value!.ProfileUpdateCount);
        Assert.Empty(logs.Entries);

        // Change name and phone in one save -> count = 1, 2 field change records.
        var first = await update.HandleAsync(customer.Id, new UpdateProfileRequest("Ada Nwosu", "+2348099990000"));
        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value!.ProfileUpdateCount);
        Assert.Equal(Now, first.Value.LastProfileUpdatedAtUtc);
        Assert.Equal(2, logs.Entries.Count);
        Assert.Contains(logs.Entries, e => e.FieldName == ProfileChangeLog.FieldNames.FullName && e.OldValue == "Ada Okafor" && e.NewValue == "Ada Nwosu");
        Assert.Contains(logs.Entries, e => e.FieldName == ProfileChangeLog.FieldNames.PhoneNumber && e.OldValue == "+2348011112222" && e.NewValue == "+2348099990000");

        // Upload profile photo -> count = 2, pre-signed URL issued, photo change logged.
        var upload = new RequestProfilePhotoUpload(
            users, new NeverBlacklisted(), storage, logs, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<RequestProfilePhotoUpload>.Instance);
        var uploaded = await upload.HandleAsync(customer.Id, new ProfilePhotoUploadRequest("image/jpeg"));
        Assert.True(uploaded.IsSuccess);
        Assert.StartsWith($"profiles/{customer.Id}/", uploaded.Value!.ObjectKey);
        Assert.Contains("https://r2.test/put/", uploaded.Value.UploadUrl);
        Assert.Equal(2, customer.ProfileUpdateCount);
        Assert.Contains(logs.Entries, e => e.FieldName == ProfileChangeLog.FieldNames.ProfilePhoto && e.OldValue == null && e.NewValue == "Updated photo");

        // Remove profile photo -> count = 3, old object deleted, removal logged.
        var remove = new RemoveProfilePhoto(users, consents, storage, logs, clock);
        var removed = await remove.HandleAsync(customer.Id);
        Assert.True(removed.IsSuccess);
        Assert.Null(removed.Value!.ProfilePhotoUrl);
        Assert.Equal(3, removed.Value.ProfileUpdateCount);
        Assert.Single(storage.DeletedKeys);
        Assert.Contains(logs.Entries, e => e.FieldName == ProfileChangeLog.FieldNames.ProfilePhoto && e.OldValue == "Previous photo" && e.NewValue == null);
    }

    [Fact]
    public async Task AdminStaff_lifecycle_enforces_last_super_admin_guard_and_revokes_sessions()
    {
        var users = new InMemoryUsers();
        var tokens = new InMemoryRefreshTokens();
        var audit = new RecordingAudit();
        var hasher = new SimpleHasher();
        var clock = new FixedClock(Now);

        var founder = User.Create("founder@tailorfit.test", "Founder", Roles.Admin);
        founder.SetAdminPermissions(AdminPermissions.SuperAdmin);
        await users.AddAsync(founder);

        var create = new CreateAdminStaff(users, hasher, audit);
        var update = new UpdateAdminStaff(users, tokens, audit, clock);
        var suspend = new SetAdminStaffSuspension(users, tokens, audit, clock);
        var resetPw = new ResetAdminStaffPassword(users, tokens, hasher, Unthrottled(clock), audit, clock);

        // Cannot demote or suspend the last active Super Admin
        var demoteSelf = await update.HandleAsync(founder.Id, founder.Id, new UpdateAdminStaffRequest(null, null, null, null, ["support"]));
        Assert.False(demoteSelf.IsSuccess);

        var suspendSelf = await suspend.SuspendAsync(founder.Id, founder.Id);
        Assert.False(suspendSelf.IsSuccess);

        // Create a scoped staff admin
        var created = await create.HandleAsync(
            founder.Id,
            new CreateAdminStaffRequest(
                "kyc.lead@tailorfit.test",
                "Ada Okafor",
                "+2348099998888",
                "KYC Specialist",
                "Trust & Safety",
                "TempPass123!",
                ["users_kyc", "support"]));

        Assert.True(created.IsSuccess);
        Assert.True(created.Value!.MustChangePassword);
        Assert.False(created.Value.IsSuperAdmin);
        Assert.Equal(["users_kyc", "support"], created.Value.Permissions);

        // Update permissions -> revokes sessions
        var updated = await update.HandleAsync(
            founder.Id,
            created.Value.UserId,
            new UpdateAdminStaffRequest(null, null, "Senior KYC Lead", null, ["users_kyc", "orders"]));
        Assert.True(updated.IsSuccess);
        Assert.Equal(["users_kyc", "orders"], updated.Value!.Permissions);
        Assert.Equal(1, tokens.RevokedAllCalls);

        // Suspend -> revokes sessions again
        var suspended = await suspend.SuspendAsync(founder.Id, created.Value.UserId);
        Assert.True(suspended.IsSuccess);
        Assert.True(suspended.Value!.IsSuspended);
        Assert.Equal(2, tokens.RevokedAllCalls);

        // Reactivate
        var reactivated = await suspend.ReactivateAsync(founder.Id, created.Value.UserId);
        Assert.True(reactivated.IsSuccess);
        Assert.False(reactivated.Value!.IsSuspended);

        // Reset temporary password -> revokes sessions and requires password change
        var reset = await resetPw.HandleAsync(founder.Id, created.Value.UserId, new ResetAdminStaffPasswordRequest("NewTemp999!"));
        Assert.True(reset.IsSuccess);
        Assert.True(reset.Value!.MustChangePassword);
        Assert.Equal(3, tokens.RevokedAllCalls);

        Assert.Equal(
            [AuditActions.AdminStaffCreated, AuditActions.AdminStaffUpdated, AuditActions.AdminStaffSuspended, AuditActions.AdminStaffReactivated, AuditActions.AdminStaffPasswordReset],
            audit.Actions);
    }

    private sealed class StubEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TailorFit.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SimpleHasher : IPasswordHasher
    {
        public string Hash(User user, string password) => $"HASH:{password}";
        public bool Verify(User user, string password) => user.PasswordHash == $"HASH:{password}";
    }

    private sealed class NeverBlacklisted : IBlacklist
    {
        public Task<bool> IsBlacklistedAsync(BlacklistCheck check, CancellationToken ct = default) => Task.FromResult(false);
    }

    private sealed class EmptyConsents : IConsentRepository
    {
        public Task<IReadOnlyList<ConsentRecord>> ListActiveAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ConsentRecord>>([]);
        public void Add(ConsentRecord record) { }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class InMemoryProfileChangeLogs : IProfileChangeLogRepository
    {
        public List<ProfileChangeLog> Entries { get; } = [];
        public void AddRange(IEnumerable<ProfileChangeLog> entries) => Entries.AddRange(entries);
        public Task<IReadOnlyList<ProfileChangeLog>> ListForUserAsync(string userId, int limit = 100, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProfileChangeLog>>(Entries.Where(e => e.UserId == userId).OrderByDescending(e => e.ChangedAtUtc).Take(limit).ToList());
    }

    private sealed class StubObjectStorage : IObjectStorage
    {
        public bool IsConfigured => true;
        public List<string> DeletedKeys { get; } = [];
        public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) => $"https://r2.test/put/{objectKey}";
        public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) => $"https://r2.test/get/{objectKey}";
        public Task<bool> ExistsAsync(string objectKey, CancellationToken ct) => Task.FromResult(true);
        public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
        {
            DeletedKeys.AddRange(objectKeys);
            return Task.FromResult(objectKeys.Count);
        }
    }

    private sealed class RecordingAudit : IAuditLog
    {
        public List<string> Actions { get; } = [];
        public Task RecordAsync(string actorUserId, string action, string subjectType, string subjectId, string? details, CancellationToken ct = default)
        {
            Actions.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryUsers : IUserRepository
    {
        private readonly List<User> _items = [];
        public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
            Task.FromResult(_items.Any(u => u.Email == normalizedEmail));
        public Task<bool> PhoneExistsAsync(string e164, string? exceptUserId = null, CancellationToken ct = default) =>
            Task.FromResult(_items.Any(u => u.PhoneNumber == e164 && u.Id != exceptUserId));
        public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(u => u.Email == normalizedEmail));
        public Task<User?> FindByPhoneAsync(string e164, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(u => u.PhoneNumber == e164));
        public Task<User?> FindByIdAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult(_items.FirstOrDefault(u => u.Id == userId));
        public Task<(IReadOnlyList<User> Items, int Total)> SearchAsync(string? role, string? search, PageRequest page, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<User>, int)>((_items, _items.Count));
        public Task<IReadOnlyList<User>> ListByRoleAsync(string role, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<User>>(_items.Where(u => u.Role == role && !u.IsDeleted).ToList());
        public Task AddAsync(User user, CancellationToken ct = default) { _items.Add(user); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private static PasswordAttempts Unthrottled(TimeProvider clock) => new(new NoThrottles(), new NoDevices(), clock);

    private sealed class NoThrottles : IPasswordThrottleRepository
    {
        public Task<TimeSpan?> TryCountAsync(string key, string? userId, DateTimeOffset now, CancellationToken ct = default) => Task.FromResult<TimeSpan?>(null);
        public Task DeleteAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteForUserAsync(string userId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class NoDevices : IKnownDeviceRepository
    {
        public Task<IReadOnlyList<KnownDevice>> ListForUserAsync(string userId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<KnownDevice>>([]);
        public Task<KnownDevice?> FindAsync(string userId, string deviceId, CancellationToken ct = default) => Task.FromResult<KnownDevice?>(null);
        public void Add(KnownDevice device) { }
    }

    private sealed class InMemoryRefreshTokens : IRefreshTokenRepository
    {
        public int RevokedAllCalls { get; private set; }
        public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken ct = default) => Task.FromResult<RefreshToken?>(null);
        public Task<IReadOnlyList<RefreshToken>> ListActiveInFamilyAsync(string familyId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RefreshToken>>([]);
        public Task<IReadOnlyList<RefreshToken>> ListActiveForUserAsync(string userId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RefreshToken>>([]);
        public Task RevokeFamilyAsync(string familyId, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
        public Task RevokeAllForUserAsync(string userId, DateTimeOffset now, CancellationToken ct = default) { RevokedAllCalls++; return Task.CompletedTask; }
        public Task RevokeForUserDeviceAsync(string userId, string deviceKey, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
        public void Add(RefreshToken token) { }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }
}
