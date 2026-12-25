using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Infrastructure.Persistence;

internal sealed class WishlistGiftConfiguration : IEntityTypeConfiguration<WishlistGift>
{
    public void Configure(EntityTypeBuilder<WishlistGift> builder)
    {
        builder.ToTable("WishlistGifts");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasMaxLength(16);
        builder.Property(g => g.CustomerUserId).HasMaxLength(64);
        builder.Property(g => g.DesignId).HasMaxLength(16);
        builder.Property(g => g.DesignTitle).HasMaxLength(WishlistGift.MaxDesignTitleLength);
        builder.Property(g => g.PayerName).HasMaxLength(GuestPayer.MaxNameLength);
        builder.Property(g => g.PayerEmail).HasMaxLength(GuestPayer.MaxEmailLength);
        builder.Property(g => g.Provider).HasMaxLength(32);
        builder.Property(g => g.Reference).HasMaxLength(64);
        builder.Property(g => g.Currency).HasMaxLength(3);
        builder.Property(g => g.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(g => g.ProviderTransactionId).HasMaxLength(64);
        builder.Property(g => g.AuthorizationUrl).HasMaxLength(500);
        builder.Property(g => g.FailureReason).HasMaxLength(WishlistGift.MaxFailureReasonLength);
        builder.Property(g => g.OrderId).HasMaxLength(16);
        builder.HasIndex(g => g.Reference).IsUnique();
        builder.HasIndex(g => new { g.CustomerUserId, g.DesignId, g.Status });
        builder.HasIndex(g => new { g.Status, g.ExpiresAtUtc });
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class WishlistGiftRepository(TailorFitDbContext db) : IWishlistGiftRepository
{
    public Task<WishlistGift?> FindByIdAsync(string giftId, CancellationToken ct = default) =>
        db.Set<WishlistGift>().FirstOrDefaultAsync(g => g.Id == giftId, ct);

    public Task<WishlistGift?> FindByReferenceAsync(string reference, CancellationToken ct = default) =>
        db.Set<WishlistGift>().FirstOrDefaultAsync(g => g.Reference == reference, ct);

    public Task<WishlistGift?> FindFundedAsync(string customerUserId, string designId, CancellationToken ct = default) =>
        db.Set<WishlistGift>()
            .Where(g => g.CustomerUserId == customerUserId && g.DesignId == designId && g.Status == WishlistGiftStatus.Funded)
            .OrderBy(g => g.FundedAtUtc)
            .ThenBy(g => g.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WishlistGift>> ListFundedAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default)
    {
        if (designIds.Count == 0) return [];
        return await db.Set<WishlistGift>().AsNoTracking()
            .Where(g => g.CustomerUserId == customerUserId && designIds.Contains(g.DesignId) && g.Status == WishlistGiftStatus.Funded)
            .OrderBy(g => g.FundedAtUtc)
            .ThenBy(g => g.Id)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WishlistGift>> ListExpiredFundedAsync(DateTimeOffset now, int limit, CancellationToken ct = default) =>
        await db.Set<WishlistGift>()
            .Where(g => g.Status == WishlistGiftStatus.Funded && g.ExpiresAtUtc != null && g.ExpiresAtUtc <= now)
            .OrderBy(g => g.ExpiresAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public Task<bool> HasOtherFundedAsync(string customerUserId, string designId, string excludeGiftId, CancellationToken ct = default) =>
        db.Set<WishlistGift>().AsNoTracking()
            .AnyAsync(g => g.CustomerUserId == customerUserId && g.DesignId == designId
                && g.Id != excludeGiftId && g.Status == WishlistGiftStatus.Funded, ct);

    public async Task<T> WithItemLockAsync<T>(string customerUserId, string designId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            return await action(ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = $"wgift:{customerUserId}:{designId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))", ct);
        var result = await action(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public void Add(WishlistGift gift) => db.Set<WishlistGift>().Add(gift);
    public void Add(Payment payment) => db.Set<Payment>().Add(payment);
    public void Add(Refund refund) => db.Set<Refund>().Add(refund);
    public void Add(LedgerTransaction transaction) => db.Set<LedgerTransaction>().Add(transaction);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
