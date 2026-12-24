using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Domain;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Infrastructure.Persistence;

internal sealed class DeliveryLegConfiguration : IEntityTypeConfiguration<DeliveryLeg>
{
    public void Configure(EntityTypeBuilder<DeliveryLeg> builder)
    {
        builder.ToTable("DeliveryLegs");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasMaxLength(16);
        builder.Property(l => l.OrderId).HasMaxLength(16);
        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(l => l.FromArea).HasMaxLength(100);
        builder.Property(l => l.ToArea).HasMaxLength(100);
        builder.Property(l => l.Currency).HasMaxLength(3);
        builder.Property(l => l.RiderId).HasMaxLength(64);
        builder.Property(l => l.RiderUserId).HasMaxLength(64);
        builder.Property(l => l.PreferredRiderId).HasMaxLength(16);

        // One open trip of each kind per order; cancelled or completed trips allow a new trip (for example after rework).
        builder.HasIndex(l => new { l.OrderId, l.Kind }).IsUnique().HasFilter("\"Status\" NOT IN ('Cancelled', 'Completed')");
        builder.HasIndex(l => new { l.Status, l.NextSearchAtUtc });
        builder.HasIndex(l => new { l.RiderUserId, l.Status });

        // Accepting, declining, expiring and reassigning all race on the same trip: xmin lets one win.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasMany(l => l.Offers).WithOne().HasForeignKey(o => o.LegId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(l => l.Offers).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(l => l.Handovers).WithOne().HasForeignKey(h => h.LegId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(l => l.Handovers).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property(l => l.PickupCode).HasMaxLength(HandoverCode.Length).IsFixedLength();
        builder.Property(l => l.DropoffCode).HasMaxLength(HandoverCode.Length).IsFixedLength();
        builder.Property(l => l.OrderMoveDue).HasMaxLength(32);
        builder.Property(l => l.TransferCode).HasMaxLength(HandoverCode.Length).IsFixedLength();
        builder.Property(l => l.GoodsWithRiderId).HasMaxLength(64);
        builder.Property(l => l.GoodsWithRiderUserId).HasMaxLength(64);
        builder.HasIndex(l => l.GoodsWithRiderUserId).HasFilter("\"GoodsWithRiderUserId\" IS NOT NULL");
        builder.Ignore(l => l.ChargedToTailor);
        builder.Ignore(l => l.IsAtCustomerStop);
        builder.HasIndex(l => l.OrderMoveDue).HasFilter("\"OrderMoveDue\" IS NOT NULL");

        builder.Ignore(l => l.PendingOffer);
        builder.Ignore(l => l.NextHandover);
        builder.Ignore(l => l.NextStop);
        builder.Ignore(l => l.IsOpen);
        builder.Ignore(l => l.ExpectedRiderPayMinor);
    }
}

internal sealed class LegHandoverConfiguration : IEntityTypeConfiguration<LegHandover>
{
    public void Configure(EntityTypeBuilder<LegHandover> builder)
    {
        builder.ToTable("DeliveryLegHandovers");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).HasMaxLength(16);
        builder.Property(h => h.LegId).HasMaxLength(16);
        builder.Property(h => h.Stage).HasConversion<string>().HasMaxLength(16);
        builder.Property(h => h.RiderUserId).HasMaxLength(64);
        builder.Property(h => h.FromRiderUserId).HasMaxLength(64);
        builder.Property(h => h.PhotoObjectKey).HasMaxLength(200);
        builder.HasIndex(h => h.RecordedAtUtc).HasFilter("\"PhotoObjectKey\" IS NOT NULL").HasDatabaseName("IX_DeliveryLegHandovers_Photos");
        // One proof per handover: a second one for the same stage is refused by the database too.
        // Goods can change riders more than once on one trip, so transfers are not limited.
        builder.HasIndex(h => new { h.LegId, h.Stage }).IsUnique().HasFilter("\"Stage\" <> 'Transfer'");
    }
}

internal sealed class CustomerHandoverSettingsConfiguration : IEntityTypeConfiguration<CustomerHandoverSettings>
{
    public void Configure(EntityTypeBuilder<CustomerHandoverSettings> builder)
    {
        builder.ToTable("CustomerHandoverSettings");
        builder.HasKey(s => s.CustomerUserId);
        builder.Property(s => s.CustomerUserId).HasMaxLength(64);
    }
}

internal sealed class CustomerHandoverSettingsRepository(TailorFitDbContext db) : ICustomerHandoverSettingsRepository
{
    private const string UniqueViolation = "23505";

    public Task<CustomerHandoverSettings?> FindAsync(string customerUserId, CancellationToken ct = default) =>
        db.Set<CustomerHandoverSettings>().FirstOrDefaultAsync(s => s.CustomerUserId == customerUserId, ct);

    public void Add(CustomerHandoverSettings settings) => db.Set<CustomerHandoverSettings>().Add(settings);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || ex.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

internal sealed class LegOfferConfiguration : IEntityTypeConfiguration<LegOffer>
{
    public void Configure(EntityTypeBuilder<LegOffer> builder)
    {
        builder.ToTable("DeliveryLegOffers");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasMaxLength(16);
        builder.Property(o => o.LegId).HasMaxLength(16);
        builder.Property(o => o.RiderId).HasMaxLength(64);
        builder.Property(o => o.RiderUserId).HasMaxLength(64);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(o => new { o.RiderUserId, o.Status });
        builder.HasIndex(o => new { o.RiderId, o.Status });
        builder.HasIndex(o => new { o.Status, o.ExpiresAtUtc });
    }
}

internal sealed class DeliveryLegRepository(TailorFitDbContext db) : IDeliveryLegRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<DeliveryLeg> Legs => db.Set<DeliveryLeg>();
    private DbSet<LegOffer> Offers => db.Set<LegOffer>();
    private IQueryable<DeliveryLeg> WithOffers => Legs.Include(l => l.Offers).Include(l => l.Handovers).AsSplitQuery();

    public Task<DeliveryLeg?> FindAsync(string legId, CancellationToken ct = default) =>
        WithOffers.FirstOrDefaultAsync(l => l.Id == legId, ct);

    public Task<DeliveryLeg?> FindByOfferAsync(string offerId, CancellationToken ct = default) =>
        WithOffers.FirstOrDefaultAsync(l => l.Offers.Any(o => o.Id == offerId), ct);

    public async Task<IReadOnlyList<DeliveryLeg>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
        await WithOffers.Where(l => l.OrderId == orderId).OrderBy(l => l.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken ct = default) =>
        await Legs.AsNoTracking()
            .Where(l => (l.Status == LegStatus.Searching && !l.AwaitingCustomer && (l.NextSearchAtUtc == null || l.NextSearchAtUtc <= now))
                || (l.Status == LegStatus.Offered && l.Offers.Any(o => o.Status == OfferStatus.Pending && o.ExpiresAtUtc < now)))
            .OrderBy(l => l.UpdatedAtUtc).ThenBy(l => l.Id)
            .Take(limit)
            .Select(l => l.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlySet<string>> BusyRiderIdsAsync(IReadOnlyCollection<string> riderIds, CancellationToken ct = default)
    {
        var offered = await Offers.AsNoTracking()
            .Where(o => riderIds.Contains(o.RiderId) && o.Status == OfferStatus.Pending)
            .Select(o => o.RiderId).ToListAsync(ct);
        var assigned = await Legs.AsNoTracking()
            .Where(l => l.RiderId != null && riderIds.Contains(l.RiderId) && l.Status == LegStatus.Assigned)
            .Select(l => l.RiderId!).ToListAsync(ct);
        return offered.Concat(assigned).ToHashSet();
    }

    public async Task<IReadOnlyList<DeliveryLeg>> ListOfferedToAsync(string riderUserId, CancellationToken ct = default) =>
        await WithOffers.AsNoTracking()
            .Where(l => l.Status == LegStatus.Offered && l.Offers.Any(o => o.RiderUserId == riderUserId && o.Status == OfferStatus.Pending))
            .OrderBy(l => l.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> ListForRiderAsync(
        string riderUserId, IReadOnlyCollection<LegStatus> statuses, PageRequest page, CancellationToken ct = default)
    {
        var query = Legs.AsNoTracking().Where(l => l.RiderUserId == riderUserId && statuses.Contains(l.Status));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.AssignedAtUtc).ThenBy(l => l.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<(IReadOnlyList<DeliveryLeg> Items, int Total)> SearchAsync(
        LegStatus? status, string? orderId, PageRequest page, CancellationToken ct = default)
    {
        var query = Legs.AsNoTracking();
        if (status is not null) query = query.Where(l => l.Status == status);
        if (orderId is not null) query = query.Where(l => l.OrderId == orderId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.CreatedAtUtc).ThenBy(l => l.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Include(l => l.Offers).Include(l => l.Handovers).AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<DeliveryLeg>> ListCompletedSinceAsync(DateTimeOffset since, int limit, CancellationToken ct = default) =>
        await Legs.AsNoTracking()
            .Where(l => l.Status == LegStatus.Completed && l.CompletedAtUtc >= since && l.RiderUserId != null && l.RiderPayMinor != null)
            .OrderBy(l => l.CompletedAtUtc).ThenBy(l => l.Id)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DeliveryLeg>> ListActiveForRiderAsync(string riderUserId, CancellationToken ct = default) =>
        await WithOffers.Where(l => l.RiderUserId == riderUserId && l.Status == LegStatus.Assigned).ToListAsync(ct);

    private static readonly LegStatus[] Open = [LegStatus.Searching, LegStatus.Offered, LegStatus.Assigned];

    public async Task<IReadOnlyList<DeliveryLeg>> ListGoodsHeldByAsync(string riderUserId, CancellationToken ct = default) =>
        await Legs.AsNoTracking()
            .Where(l => l.GoodsWithRiderUserId == riderUserId && Open.Contains(l.Status))
            .OrderBy(l => l.PickedUpAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListStalledAsync(
        DateTimeOffset assignedBefore, DateTimeOffset collectedBefore, int limit, CancellationToken ct = default) =>
        await Legs.AsNoTracking()
            .Where(l => l.Status == LegStatus.Assigned && l.StalledAlertAtUtc == null && l.DroppedOffAtUtc == null
                && (l.PickedUpAtUtc == null
                    ? l.AssignedAtUtc <= assignedBefore
                    : l.PickedUpAtUtc <= collectedBefore && l.AssignedAtUtc <= collectedBefore))
            .OrderBy(l => l.AssignedAtUtc).ThenBy(l => l.Id)
            .Take(limit)
            .Select(l => l.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DeliveryLeg>> ListOrderMovesDueAsync(int limit, CancellationToken ct = default) =>
        await WithOffers.Where(l => l.OrderMoveDue != null).OrderBy(l => l.UpdatedAtUtc).ThenBy(l => l.Id).Take(limit).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListOpenOrderIdsAsync(int limit, int skip = 0, CancellationToken ct = default) =>
        await Legs.AsNoTracking()
            .Where(l => l.Status == LegStatus.Searching || l.Status == LegStatus.Offered || l.Status == LegStatus.Assigned)
            .GroupBy(l => l.OrderId)
            .OrderBy(g => g.Min(l => l.CreatedAtUtc))
            .Skip(skip)
            .Take(limit)
            .Select(g => g.Key)
            .ToListAsync(ct);

    public Task<int> CountUnassignedAsync(DateTimeOffset now, CancellationToken ct = default) =>
        Legs.AsNoTracking()
            .CountAsync(l => l.Status == LegStatus.Offered
                || (l.Status == LegStatus.Searching
                    && !l.AwaitingCustomer
                    && (l.EmptySearches > 0 || l.NextSearchAtUtc == null || l.NextSearchAtUtc <= now)), ct);

    public void Add(DeliveryLeg leg) => Legs.Add(leg);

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

/// <summary>Handovers that still have a photo, with the order they belong to, for the retention sweep.</summary>
internal sealed class HandoverPhotoStore(TailorFitDbContext db) : IHandoverPhotoStore
{
    public async Task<IReadOnlyList<HandoverPhoto>> ListAsync(
        DateTimeOffset recordedBefore, HandoverPhotoCursor? after, int limit, CancellationToken ct = default)
    {
        var query =
            from h in db.Set<LegHandover>().AsNoTracking()
            join l in db.Set<DeliveryLeg>().AsNoTracking() on h.LegId equals l.Id
            where h.PhotoObjectKey != null && h.RecordedAtUtc < recordedBefore
            select new { h.Id, l.OrderId, h.PhotoObjectKey, h.RecordedAtUtc };
        if (after is { } cursor)
            query = query.Where(x => x.RecordedAtUtc > cursor.RecordedAtUtc
                || (x.RecordedAtUtc == cursor.RecordedAtUtc && string.Compare(x.Id, cursor.HandoverId) > 0));

        return await query
            .OrderBy(x => x.RecordedAtUtc).ThenBy(x => x.Id)
            .Take(limit)
            .Select(x => new HandoverPhoto(x.Id, x.OrderId, x.PhotoObjectKey!, x.RecordedAtUtc))
            .ToListAsync(ct);
    }

    public Task MarkDeletedAsync(IReadOnlyCollection<string> handoverIds, DateTimeOffset now, CancellationToken ct = default) =>
        db.Set<LegHandover>()
            .Where(h => handoverIds.Contains(h.Id))
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.PhotoObjectKey, (string?)null)
                .SetProperty(h => h.PhotoDeletedAtUtc, now), ct);
}
