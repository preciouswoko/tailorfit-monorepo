using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Persistence;

internal sealed class KnownDeviceConfiguration : IEntityTypeConfiguration<KnownDevice>
{
    public void Configure(EntityTypeBuilder<KnownDevice> builder)
    {
        builder.ToTable("KnownDevices");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.DeviceKey).HasMaxLength(80);
        builder.Property(d => d.Label).HasMaxLength(40);
        builder.Property(d => d.LastIpAddress).HasMaxLength(64);
        builder.Property(d => d.LastCountry).HasMaxLength(2);
        builder.Ignore(d => d.IsActive);
        builder.HasIndex(d => new { d.UserId, d.DeviceKey }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> builder)
    {
        builder.ToTable("SecurityEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Type).HasMaxLength(32);
        builder.Property(e => e.IpAddress).HasMaxLength(64);
        builder.Property(e => e.Country).HasMaxLength(2);
        builder.Property(e => e.DeviceKey).HasMaxLength(80);
        builder.Property(e => e.DeviceLabel).HasMaxLength(40);
        builder.Property(e => e.Detail).HasMaxLength(SecurityEvent.MaxDetailLength);
        builder.HasIndex(e => new { e.UserId, e.Type, e.CreatedAtUtc });
        builder.HasIndex(e => e.CreatedAtUtc);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class LoginChallengeConfiguration : IEntityTypeConfiguration<LoginChallenge>
{
    public void Configure(EntityTypeBuilder<LoginChallenge> builder)
    {
        builder.ToTable("LoginChallenges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.CodeHash).HasMaxLength(64);
        builder.Property(c => c.DeviceKey).HasMaxLength(80);
        builder.HasIndex(c => c.ExpiresAtUtc);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);

        // Two requests racing with the same code: only one may complete the challenge.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PasswordThrottleConfiguration : IEntityTypeConfiguration<PasswordThrottle>
{
    public void Configure(EntityTypeBuilder<PasswordThrottle> builder)
    {
        builder.ToTable("PasswordThrottles");
        builder.HasKey(t => t.Key);
        builder.Property(t => t.Key).HasMaxLength(128);
        builder.HasIndex(t => t.UserId);
        builder.HasIndex(t => t.LastAttemptAtUtc);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class KnownDeviceRepository(TailorFitDbContext db) : IKnownDeviceRepository
{
    private DbSet<KnownDevice> Devices => db.Set<KnownDevice>();

    public async Task<IReadOnlyList<KnownDevice>> ListForUserAsync(string userId, CancellationToken ct = default)
    {
        // Include devices added in this unit of work but not saved yet.
        var saved = await Devices.Where(d => d.UserId == userId).ToListAsync(ct);
        var pending = Devices.Local.Where(d => d.UserId == userId && !saved.Contains(d));
        return saved.Concat(pending).ToList();
    }

    public Task<KnownDevice?> FindAsync(string userId, string deviceId, CancellationToken ct = default) =>
        Devices.FirstOrDefaultAsync(d => d.UserId == userId && d.Id == deviceId, ct);

    public void Add(KnownDevice device) => Devices.Add(device);
}

internal sealed class SecurityEventRepository(TailorFitDbContext db) : ISecurityEventRepository
{
    private DbSet<SecurityEvent> Events => db.Set<SecurityEvent>();

    public void Add(SecurityEvent securityEvent) => Events.Add(securityEvent);

    public Task<int> CountSinceAsync(string userId, string type, DateTimeOffset since, CancellationToken ct = default) =>
        Events.CountAsync(e => e.UserId == userId && e.Type == type && e.CreatedAtUtc >= since, ct);

    public async Task<IReadOnlyList<string>> ListCountriesAsync(string userId, CancellationToken ct = default) =>
        await Events.AsNoTracking()
            .Where(e => e.UserId == userId && e.Country != null
                && (e.Type == SecurityEventTypes.SignIn || e.Type == SecurityEventTypes.SignUp))
            .Select(e => e.Country!)
            .Distinct()
            .ToListAsync(ct);

    public async Task<PagedResponse<SecurityEvent>> ListAsync(string? userId, string? type, PageRequest page, CancellationToken ct = default)
    {
        var query = Events.AsNoTracking();
        if (userId is not null) query = query.Where(e => e.UserId == userId);
        if (type is not null) query = query.Where(e => e.Type == type);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.CreatedAtUtc).ThenByDescending(e => e.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResponse<SecurityEvent>(items, page.Page, page.PageSize, total);
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default) =>
        Events.Where(e => e.CreatedAtUtc < cutoff).ExecuteDeleteAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class LoginChallengeRepository(TailorFitDbContext db) : ILoginChallengeRepository
{
    private DbSet<LoginChallenge> Challenges => db.Set<LoginChallenge>();

    public Task<LoginChallenge?> FindAsync(string challengeId, CancellationToken ct = default) =>
        Challenges.FirstOrDefaultAsync(c => c.Id == challengeId, ct);

    public void Add(LoginChallenge challenge) => Challenges.Add(challenge);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken ct = default) =>
        Challenges.Where(c => c.ExpiresAtUtc < now).ExecuteDeleteAsync(ct);
}

internal sealed class PasswordThrottleRepository(TailorFitDbContext db) : IPasswordThrottleRepository
{
    private DbSet<PasswordThrottle> Throttles => db.Set<PasswordThrottle>();

    public async Task<TimeSpan?> TryCountAsync(string key, string? userId, DateTimeOffset now, CancellationToken ct = default)
    {
        // The lock makes tries sent at the same time count one after another, also before the first row exists.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))", ct);

        var throttle = await Throttles.FirstOrDefaultAsync(t => t.Key == key, ct);
        if (throttle is null)
        {
            throttle = PasswordThrottle.Start(key, userId);
            Throttles.Add(throttle);
        }

        var wait = throttle.TryCount(now);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        // The row is deleted without the change tracker, so it must not stay tracked.
        db.Entry(throttle).State = EntityState.Detached;
        return wait;
    }

    public Task DeleteAsync(string key, CancellationToken ct = default) => Throttles.Where(t => t.Key == key).ExecuteDeleteAsync(ct);

    public Task DeleteForUserAsync(string userId, CancellationToken ct = default) =>
        Throttles.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default) =>
        Throttles.Where(t => t.LastAttemptAtUtc < cutoff).ExecuteDeleteAsync(ct);
}

internal sealed class DormancyQueries(TailorFitDbContext db) : IDormancyQueries
{
    public async Task<IReadOnlyList<User>> ListNewlyDormantAsync(DateTimeOffset inactiveSince, int limit, CancellationToken ct = default) =>
        await db.Set<User>()
            .Where(u => u.Role != Roles.Admin
                && u.DeletedAtUtc == null
                && u.DormantAlertedAtUtc == null
                && (u.LastActiveAtUtc ?? u.CreatedAtUtc) < inactiveSince)
            .OrderBy(u => u.LastActiveAtUtc ?? u.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(ct);
}

internal sealed class AccountDeletionStore(TailorFitDbContext db) : IAccountDeletionStore
{
    public async Task<IReadOnlyList<User>> ListDueForErasureAsync(DateTimeOffset now, int limit, CancellationToken ct = default) =>
        await db.Set<User>()
            .Where(u => u.DeletedAtUtc == null && u.DeletionScheduledForUtc != null && u.DeletionScheduledForUtc <= now)
            .OrderBy(u => u.DeletionScheduledForUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<User>> ListDueForRetainedPurgeAsync(DateTimeOffset deletedBefore, int limit, CancellationToken ct = default) =>
        await db.Set<User>()
            .Where(u => u.DeletedAtUtc != null && u.DeletedAtUtc <= deletedBefore && u.RetainedRecordsPurgedAtUtc == null)
            .OrderBy(u => u.DeletedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task DeleteSignInDataAsync(string userId, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.Set<RefreshToken>().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<PasswordResetToken>().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<LoginChallenge>().Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<PasswordThrottle>().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<KnownDevice>().Where(d => d.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<SecurityEvent>().Where(e => e.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<ProfileChangeLog>().Where(c => c.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<ConsentRecord>()
            .Where(c => c.UserId == userId && c.WithdrawnAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.WithdrawnAtUtc, now), ct);
    }
}
