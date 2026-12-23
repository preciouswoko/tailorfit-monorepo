using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Wishlists.Application;
using TailorFit.Modules.Wishlists.Domain;

namespace TailorFit.Modules.Wishlists.Infrastructure.Persistence;

internal sealed class WishlistConfiguration : IEntityTypeConfiguration<Wishlist>
{
    public void Configure(EntityTypeBuilder<Wishlist> builder)
    {
        builder.ToTable("Wishlists");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).HasMaxLength(16);
        builder.Property(w => w.CustomerUserId).HasMaxLength(64);
        builder.Property(w => w.ShareToken).HasMaxLength(Wishlist.ShareTokenLength);
        builder.HasIndex(w => w.CustomerUserId).IsUnique();
        builder.HasIndex(w => w.ShareToken).IsUnique();
        builder.HasMany(w => w.Items).WithOne().HasForeignKey(i => i.WishlistId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(w => w.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class WishlistItemConfiguration : IEntityTypeConfiguration<WishlistItem>
{
    public void Configure(EntityTypeBuilder<WishlistItem> builder)
    {
        builder.ToTable("WishlistItems");
        // One row per design, also when the same design is saved twice at once.
        builder.HasKey(i => new { i.WishlistId, i.DesignId });
        builder.Property(i => i.WishlistId).HasMaxLength(16);
        builder.Property(i => i.DesignId).HasMaxLength(Wishlist.MaxDesignIdLength);
    }
}

internal sealed class WishlistRepository(TailorFitDbContext db) : IWishlistRepository
{
    private IQueryable<Wishlist> Wishlists => db.Set<Wishlist>().Include(w => w.Items);

    public Task<Wishlist?> FindForCustomerAsync(string customerUserId, CancellationToken ct = default) =>
        Wishlists.FirstOrDefaultAsync(w => w.CustomerUserId == customerUserId, ct);

    public Task<Wishlist?> FindByShareTokenAsync(string shareToken, CancellationToken ct = default) =>
        Wishlists.AsNoTracking().FirstOrDefaultAsync(w => w.ShareToken == shareToken, ct);

    public void Add(Wishlist wishlist) => db.Set<Wishlist>().Add(wishlist);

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

/// <summary>Account deletion (T41b): the wishlist goes, and with it the shared link.</summary>
internal sealed class WishlistAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) =>
        db.Set<Wishlist>().Where(w => w.CustomerUserId == userId).ExecuteDeleteAsync(ct);

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
