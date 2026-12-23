using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Infrastructure.Persistence;

internal sealed class VoucherConfiguration : IEntityTypeConfiguration<Voucher>
{
    public void Configure(EntityTypeBuilder<Voucher> builder)
    {
        builder.ToTable("Vouchers");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasMaxLength(16);
        builder.Property(v => v.Code).HasMaxLength(VoucherCode.MaxLength);
        builder.Property(v => v.Description).HasMaxLength(Voucher.MaxDescriptionLength);
        builder.Property(v => v.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(v => v.Currency).HasMaxLength(3);
        builder.Property(v => v.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(v => v.StopReason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(v => v.CreatedByUserId).HasMaxLength(64);
        builder.Property(v => v.StoppedByUserId).HasMaxLength(64);
        builder.Property(v => v.TailorId).HasMaxLength(16);
        builder.Property(v => v.TailorUserId).HasMaxLength(64);
        builder.HasIndex(v => v.Code).IsUnique();
        builder.HasIndex(v => v.TailorUserId);
        // Two checkouts taking the last use of a limited voucher: xmin lets one win.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class VoucherUseConfiguration : IEntityTypeConfiguration<VoucherUse>
{
    public void Configure(EntityTypeBuilder<VoucherUse> builder)
    {
        builder.ToTable("VoucherUses");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).HasMaxLength(32);
        builder.Property(u => u.VoucherId).HasMaxLength(16);
        builder.Property(u => u.OrderId).HasMaxLength(16);
        builder.Property(u => u.CustomerUserId).HasMaxLength(64);
        builder.HasOne<Voucher>().WithMany().HasForeignKey(u => u.VoucherId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(u => u.OrderId).IsUnique().HasFilter("\"ReleasedAtUtc\" IS NULL");
        // Each use is a numbered slot: two checkouts can't both take the customer's last one.
        builder.HasIndex(u => new { u.VoucherId, u.CustomerUserId, u.Slot }).IsUnique().HasFilter("\"ReleasedAtUtc\" IS NULL");
    }
}

internal sealed class SavedVoucherConfiguration : IEntityTypeConfiguration<SavedVoucher>
{
    public void Configure(EntityTypeBuilder<SavedVoucher> builder)
    {
        builder.ToTable("SavedVouchers");
        builder.HasKey(s => new { s.CustomerUserId, s.VoucherId });
        builder.Property(s => s.VoucherId).HasMaxLength(16);
        builder.Property(s => s.CustomerUserId).HasMaxLength(64);
        builder.HasOne<Voucher>().WithMany().HasForeignKey(s => s.VoucherId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class VoucherRepository(TailorFitDbContext db) : IVoucherRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<Voucher> All => db.Set<Voucher>();
    private DbSet<VoucherUse> Uses => db.Set<VoucherUse>();
    private DbSet<SavedVoucher> Saved => db.Set<SavedVoucher>();

    public Task<Voucher?> FindByCodeAsync(string code, CancellationToken ct = default) => All.FirstOrDefaultAsync(v => v.Code == code, ct);

    public Task<Voucher?> FindAsync(string voucherId, CancellationToken ct = default) => All.FirstOrDefaultAsync(v => v.Id == voucherId, ct);

    public async Task<IReadOnlyList<Voucher>> ListOfferedAsync(
        string customerUserId, string? tailorId, DateTimeOffset now, CancellationToken ct = default) =>
        await All.AsNoTracking()
            .Where(v => v.StoppedAtUtc == null && v.StartsAtUtc <= now && (v.ExpiresAtUtc == null || v.ExpiresAtUtc > now)
                && (v.Remaining == null || v.Remaining > 0)
                && (tailorId == null || v.TailorId == null || v.TailorId == tailorId)
                && ((v.Listed && (v.TailorId == null || v.TailorId == tailorId))
                    || Saved.Any(s => s.VoucherId == v.Id && s.CustomerUserId == customerUserId)))
            .OrderBy(v => v.ExpiresAtUtc == null).ThenBy(v => v.ExpiresAtUtc).ThenBy(v => v.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<ILookup<string, int>> SlotsHeldAsync(
        string customerUserId, IReadOnlyCollection<string> voucherIds, CancellationToken ct = default) =>
        (await Uses.AsNoTracking()
            .Where(u => u.CustomerUserId == customerUserId && voucherIds.Contains(u.VoucherId) && u.ReleasedAtUtc == null)
            .Select(u => new { u.VoucherId, u.Slot })
            .ToListAsync(ct))
        .ToLookup(u => u.VoucherId, u => u.Slot);

    public Task<bool> IsSavedAsync(string voucherId, string customerUserId, CancellationToken ct = default) =>
        Saved.AnyAsync(s => s.VoucherId == voucherId && s.CustomerUserId == customerUserId, ct);

    public Task<VoucherUse?> FindHeldForOrderAsync(string orderId, CancellationToken ct = default) =>
        Uses.FirstOrDefaultAsync(u => u.OrderId == orderId && u.ReleasedAtUtc == null, ct);

    public async Task<(IReadOnlyList<Voucher> Items, int Total)> SearchAsync(VoucherSearch search, PageRequest page, CancellationToken ct = default)
    {
        var query = All.AsNoTracking();
        if (search.CodePart is not null) query = query.Where(v => v.Code.Contains(search.CodePart));
        if (search.FromTailors is { } fromTailors) query = query.Where(v => (v.TailorUserId != null) == fromTailors);
        if (search.TailorUserId is not null) query = query.Where(v => v.TailorUserId == search.TailorUserId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(v => v.CreatedAtUtc).ThenBy(v => v.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyDictionary<string, VoucherTotals>> TotalsAsync(IReadOnlyCollection<string> voucherIds, CancellationToken ct = default) =>
        await Uses.AsNoTracking()
            .Where(u => voucherIds.Contains(u.VoucherId) && u.ReleasedAtUtc == null)
            .GroupBy(u => u.VoucherId)
            .Select(g => new { VoucherId = g.Key, Uses = g.Count(), DiscountMinor = g.Sum(u => u.DiscountMinor) })
            .ToDictionaryAsync(t => t.VoucherId, t => new VoucherTotals(t.Uses, t.DiscountMinor), ct);

    public Task<int> CountActiveForTailorAsync(string tailorUserId, DateTimeOffset now, CancellationToken ct = default) =>
        All.CountAsync(v => v.TailorUserId == tailorUserId && v.StoppedAtUtc == null && (v.ExpiresAtUtc == null || v.ExpiresAtUtc > now)
            && (v.Remaining == null || v.Remaining > 0), ct);

    public void Add(Voucher voucher) => All.Add(voucher);

    public void Add(VoucherUse use) => Uses.Add(use);

    public void Add(SavedVoucher saved) => Saved.Add(saved);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

/// <summary>
/// Account deletion (T41b): the codes a customer saved go, and a tailor's own codes stop working. Voucher uses stay with the orders they belong to: they are
/// part of the money record and hold only the anonymised account's id.
/// </summary>
internal sealed class PricingAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.Set<SavedVoucher>().Where(s => s.CustomerUserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<Voucher>().Where(v => v.TailorUserId == userId && v.StoppedAtUtc == null)
            .ExecuteUpdateAsync(v => v
                .SetProperty(x => x.StoppedAtUtc, now)
                .SetProperty(x => x.StopReason, "The tailor's account was deleted"), ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
