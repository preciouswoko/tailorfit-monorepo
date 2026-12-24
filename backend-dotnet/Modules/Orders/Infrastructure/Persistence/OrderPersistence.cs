using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Domain;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Orders.Infrastructure.Persistence;

/// <summary>Keeps a design photo's file while any order still shows it.</summary>
internal sealed class OrderDesignPhotoUse(TailorFitDbContext db) : IDesignPhotoUse
{
    public Task<bool> IsInUseAsync(string designId, string objectKey, CancellationToken ct = default) =>
        db.Set<Order>().AnyAsync(o => o.DesignId == designId && o.DesignPhotoObjectKeys.Contains(objectKey), ct);
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasMaxLength(16);
        builder.Property(o => o.CustomerUserId).HasMaxLength(64);
        builder.Property(o => o.TailorId).HasMaxLength(16);
        builder.Property(o => o.TailorUserId).HasMaxLength(64);
        builder.Property(o => o.DesignId).HasMaxLength(16);
        builder.Property(o => o.CustomRequestId).HasMaxLength(16);
        builder.Property(o => o.CustomQuoteId).HasMaxLength(16);
        builder.Property(o => o.PreferredRiderId).HasMaxLength(16);
        builder.Property(o => o.Title).HasMaxLength(Order.MaxTitleLength);
        builder.Property(o => o.Currency).HasMaxLength(3);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(o => o.StatusBeforeDispute).HasConversion<string>().HasMaxLength(24);

        builder.Property(o => o.CollectionCode).HasMaxLength(HandoverCode.Length).IsFixedLength();

        builder.HasIndex(o => new { o.CustomerUserId, o.Status });
        builder.HasIndex(o => new { o.TailorUserId, o.Status });
        builder.HasIndex(o => o.DesignId);
        builder.HasIndex(o => o.CustomRequestId);
        builder.HasIndex(o => o.CustomQuoteId);
        builder.HasIndex(o => new { o.Status, o.UpdatedAtUtc });

        builder.HasMany(o => o.Events).WithOne().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Riders).WithOne().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(o => o.Riders).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(o => o.Photos).WithOne().HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Photos).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property(o => o.MeasurementSetId).HasMaxLength(64);
        builder.Property(o => o.MeasurementVersionId).HasMaxLength(64);
        builder.Property(o => o.Notes).HasMaxLength(Order.MaxNotesLength);
        builder.Property(o => o.TopHem).HasConversion<string>().HasMaxLength(16);
        builder.Property(o => o.TrouserHem).HasConversion<string>().HasMaxLength(16);
        builder.Property(o => o.DesignSpec).HasJsonConversion();
        builder.OwnsOne(o => o.DeliveryAddress, a => ConfigureAddress(a, "Delivery"));
        builder.OwnsOne(o => o.MaterialPickupAddress, a => ConfigureAddress(a, "Pickup"));
        builder.OwnsOne(o => o.Pricing, p =>
        {
            p.Property(x => x.CommissionBps).HasColumnName("PricingCommissionBps");
            p.Property(x => x.TailorShareBps).HasColumnName("PricingTailorShareBps");
            p.Property(x => x.RiderFeePerLegMinor).HasColumnName("PricingRiderFeePerLegMinor");
            p.Property(x => x.RiderCommissionBps).HasColumnName("PricingRiderCommissionBps");
            p.Property(x => x.RiderShareBps).HasColumnName("PricingRiderShareBps");
            p.Property(x => x.CommissionRuleId).HasColumnName("PricingCommissionRuleId").HasMaxLength(64);
            p.Property(x => x.RiderFeeRuleId).HasColumnName("PricingRiderFeeRuleId").HasMaxLength(64);
            p.Property(x => x.RiderCommissionRuleId).HasColumnName("PricingRiderCommissionRuleId").HasMaxLength(64);
            p.Property(x => x.ResolvedAtUtc).HasColumnName("PricingResolvedAtUtc");
            p.Property(x => x.ServiceFeeBps).HasColumnName("PricingServiceFeeBps");
            p.Property(x => x.ServiceFeeRuleId).HasColumnName("PricingServiceFeeRuleId").HasMaxLength(64);
        });
        builder.OwnsOne(o => o.Charges, c =>
        {
            c.Property(x => x.GarmentMinor).HasColumnName("ChargeGarmentMinor");
            c.Property(x => x.GarmentTaxMinor).HasColumnName("ChargeGarmentTaxMinor");
            c.Property(x => x.DeliveryLegs).HasColumnName("ChargeDeliveryLegs");
            c.Property(x => x.DeliveryFeeMinor).HasColumnName("ChargeDeliveryFeeMinor");
            c.Property(x => x.DeliveryTaxMinor).HasColumnName("ChargeDeliveryTaxMinor");
            c.Property(x => x.ServiceFeeMinor).HasColumnName("ChargeServiceFeeMinor");
            c.Property(x => x.ServiceFeeTaxMinor).HasColumnName("ChargeServiceFeeTaxMinor");
            c.Property(x => x.TotalMinor).HasColumnName("ChargeTotalMinor");
            c.Property(x => x.TaxMinor).HasColumnName("ChargeTaxMinor");
            c.Property(x => x.TaxRuleId).HasColumnName("ChargeTaxRuleId").HasMaxLength(16);
            c.Property(x => x.TaxName).HasColumnName("ChargeTaxName").HasMaxLength(32);
            c.Property(x => x.TaxCountryCode).HasColumnName("ChargeTaxCountryCode").HasMaxLength(2);
            c.Property(x => x.TaxRateBps).HasColumnName("ChargeTaxRateBps");
            c.Property(x => x.DeliveryExtrasMinor).HasColumnName("ChargeDeliveryExtrasMinor");
            c.Property(x => x.DiscountMinor).HasColumnName("ChargeDiscountMinor");
            c.Property(x => x.DiscountTaxMinor).HasColumnName("ChargeDiscountTaxMinor");
            c.Property(x => x.VoucherId).HasColumnName("ChargeVoucherId").HasMaxLength(16);
            c.Property(x => x.VoucherCode).HasColumnName("ChargeVoucherCode").HasMaxLength(20);
            c.Property(x => x.DiscountPaidByTailor).HasColumnName("ChargeDiscountPaidByTailor");
        });

        builder.OwnsOne(o => o.Delivery, d =>
        {
            d.Property(x => x.Method).HasColumnName("DlvMethod").HasConversion<string>().HasMaxLength(16);
            d.Property(x => x.Express).HasColumnName("DlvExpress");
            d.Property(x => x.TailorLatitude).HasColumnName("DlvTailorLatitude");
            d.Property(x => x.TailorLongitude).HasColumnName("DlvTailorLongitude");
            d.Property(x => x.TariffId).HasColumnName("DlvTariffId").HasMaxLength(16);
            d.Property(x => x.FixedFeeRuleId).HasColumnName("DlvFixedFeeRuleId").HasMaxLength(16);
            d.Property(x => x.DeliveryDistanceMeters).HasColumnName("DlvDeliveryDistanceMeters");
            d.Property(x => x.DeliveryDurationSeconds).HasColumnName("DlvDeliveryDurationSeconds");
            d.Property(x => x.DeliveryBaseMinor).HasColumnName("DlvDeliveryBaseMinor");
            d.Property(x => x.DeliveryDistanceFeeMinor).HasColumnName("DlvDeliveryDistanceFeeMinor");
            d.Property(x => x.DeliveryHandlingMinor).HasColumnName("DlvDeliveryHandlingMinor");
            d.Property(x => x.DeliveryExpressMinor).HasColumnName("DlvDeliveryExpressMinor");
            d.Property(x => x.DeliveryLongDistanceMinor).HasColumnName("DlvDeliveryLongDistanceMinor");
            d.Property(x => x.HasMaterialPickupTrip).HasColumnName("DlvHasMaterialPickupTrip");
            d.Property(x => x.PickupDistanceMeters).HasColumnName("DlvPickupDistanceMeters");
            d.Property(x => x.PickupDurationSeconds).HasColumnName("DlvPickupDurationSeconds");
            d.Property(x => x.PickupBaseMinor).HasColumnName("DlvPickupBaseMinor");
            d.Property(x => x.PickupDistanceFeeMinor).HasColumnName("DlvPickupDistanceFeeMinor");
            d.Property(x => x.PickupHandlingMinor).HasColumnName("DlvPickupHandlingMinor");
            d.Property(x => x.PickupLongDistanceMinor).HasColumnName("DlvPickupLongDistanceMinor");
            d.Property(x => x.PickupRiderBasisMinor).HasColumnName("DlvPickupRiderBasisMinor");
            d.Property(x => x.DeliveryRiderBasisMinor).HasColumnName("DlvDeliveryRiderBasisMinor");
            d.Property(x => x.PickupFreeTrip).HasColumnName("DlvPickupFreeTrip").HasMaxLength(16);
            d.Property(x => x.DeliveryFreeTrip).HasColumnName("DlvDeliveryFreeTrip").HasMaxLength(16);
            d.Ignore(x => x.DeliveryTripMinor);
            d.Ignore(x => x.PickupTripMinor);
            d.Ignore(x => x.TotalMinor);
            d.Ignore(x => x.Trips);
        });
        builder.Ignore(o => o.IsSelfPickup);
        builder.Ignore(o => o.DueDate);
        builder.Ignore(o => o.TailorAtFault);
        builder.Ignore(o => o.HasFabricReturnPhoto);
        builder.Ignore(o => o.IsWaitingForTimeline);
        builder.OwnsOne(o => o.FabricReturn, f =>
        {
            f.Property(x => x.DueAtUtc).HasColumnName("FabricReturnDueAtUtc");
            f.Property(x => x.CollectedAtUtc).HasColumnName("FabricReturnCollectedAtUtc");
            f.Property(x => x.HeldBackAtUtc).HasColumnName("FabricReturnHeldBackAtUtc");
            f.Property(x => x.ClosedAtUtc).HasColumnName("FabricReturnClosedAtUtc");
            f.Ignore(x => x.IsWaiting);
            f.Ignore(x => x.PausesPayouts);
            // Few orders ever have one: the hourly sweep and every tailor payout look here.
            f.HasIndex(x => x.DueAtUtc).HasFilter("\"FabricReturnDueAtUtc\" IS NOT NULL").HasDatabaseName("IX_Orders_FabricReturns");
        });
        builder.OwnsOne(o => o.Extension, e =>
        {
            e.Property(x => x.PreviousDate).HasColumnName("ExtensionPreviousDate");
            e.Property(x => x.RequestedDate).HasColumnName("ExtensionRequestedDate");
            e.Property(x => x.Reason).HasColumnName("ExtensionReason").HasMaxLength(Order.MaxReasonLength);
            e.Property(x => x.RequestedAtUtc).HasColumnName("ExtensionRequestedAtUtc");
            e.Property(x => x.Status).HasColumnName("ExtensionStatus").HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.AnsweredAtUtc).HasColumnName("ExtensionAnsweredAtUtc");
        });
        // The late-order sweep looks for orders being made whose date has passed.
        builder.HasIndex(o => new { o.Status, o.CompletionDate });

        // Two racing transitions: only one wins; the other gets 409.
        builder.Property<uint>("Version").IsRowVersion();
    }

    private static void ConfigureAddress<T>(OwnedNavigationBuilder<Order, T> a, string prefix) where T : class
    {
        a.Property(nameof(OrderAddress.Line)).HasColumnName($"{prefix}Line").HasMaxLength(OrderAddress.MaxLineLength);
        a.Property(nameof(OrderAddress.City)).HasColumnName($"{prefix}City").HasMaxLength(OrderAddress.MaxCityLength);
        a.Property(nameof(OrderAddress.Region)).HasColumnName($"{prefix}Region").HasMaxLength(OrderAddress.MaxRegionLength);
        a.Property(nameof(OrderAddress.CountryCode)).HasColumnName($"{prefix}CountryCode").HasMaxLength(2);
        a.Property(nameof(OrderAddress.PostalCode)).HasColumnName($"{prefix}PostalCode").HasMaxLength(OrderAddress.MaxPostalCodeLength);
        a.Property(nameof(OrderAddress.PhoneNumber)).HasColumnName($"{prefix}PhoneNumber").HasMaxLength(OrderAddress.MaxPhoneLength);
        a.Property(nameof(OrderAddress.Directions)).HasColumnName($"{prefix}Directions").HasMaxLength(OrderAddress.MaxDirectionsLength);
        a.Property(nameof(OrderAddress.Latitude)).HasColumnName($"{prefix}Latitude");
        a.Property(nameof(OrderAddress.Longitude)).HasColumnName($"{prefix}Longitude");
        a.Ignore(nameof(OrderAddress.HasLocation));
    }
}

internal sealed class OrderEventConfiguration : IEntityTypeConfiguration<OrderEvent>
{
    public void Configure(EntityTypeBuilder<OrderEvent> builder)
    {
        builder.ToTable("OrderEvents");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.OrderId).HasMaxLength(16);
        builder.Property(e => e.FromStatus).HasConversion<string>().HasMaxLength(24);
        builder.Property(e => e.ToStatus).HasConversion<string>().HasMaxLength(24);
        builder.Property(e => e.Actor).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.ActorUserId).HasMaxLength(64);
        builder.Property(e => e.RiderUserId).HasMaxLength(64);
        builder.Property(e => e.Reason).HasMaxLength(Order.MaxReasonLength);
        builder.HasIndex(e => new { e.OrderId, e.Sequence }).IsUnique();
    }
}

internal sealed class OrderPhotoConfiguration : IEntityTypeConfiguration<OrderPhoto>
{
    public void Configure(EntityTypeBuilder<OrderPhoto> builder)
    {
        builder.ToTable("OrderPhotos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.OrderId).HasMaxLength(16);
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.ObjectKey).HasMaxLength(200);
        builder.HasIndex(p => p.OrderId);
        builder.HasIndex(p => p.TakenAtUtc).HasFilter("\"ObjectKey\" IS NOT NULL").HasDatabaseName("IX_OrderPhotos_Stored");
    }
}

internal sealed class OrderRiderConfiguration : IEntityTypeConfiguration<OrderRider>
{
    public void Configure(EntityTypeBuilder<OrderRider> builder)
    {
        builder.ToTable("OrderRiders");
        builder.HasKey(r => new { r.OrderId, r.RiderUserId });
        builder.Property(r => r.OrderId).HasMaxLength(16);
        builder.Property(r => r.RiderUserId).HasMaxLength(64);
        builder.HasIndex(r => r.RiderUserId);
    }
}

internal sealed class OrderRepository(TailorFitDbContext db) : IOrderRepository
{
    public Task<Order?> FindAsync(string orderId, CancellationToken ct = default) =>
        db.Set<Order>().Include(o => o.Events).Include(o => o.Riders).Include(o => o.Photos).AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);

    public void Add(Order order) => db.Set<Order>().Add(order);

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

internal sealed class OrderQueries(TailorFitDbContext db) : IOrderQueries
{
    private static readonly OrderStatus[] Awaiting = [OrderStatus.Placed, OrderStatus.Accepted];

    public async Task<(IReadOnlyList<Order> Items, int Total)> ListAsync(OrderListQuery query, CancellationToken ct = default)
    {
        var orders = db.Set<Order>().AsNoTracking();
        orders = query.Party switch
        {
            OrderActor.Customer => orders.Where(o => o.CustomerUserId == query.UserId),
            OrderActor.Tailor => orders.Where(o => o.TailorUserId == query.UserId),
            OrderActor.Rider => orders.Where(o => o.Riders.Any(r => r.RiderUserId == query.UserId)),
            _ => orders.Where(_ => false)
        };
        if (query.Statuses is not null) orders = orders.Where(o => query.Statuses.Contains(o.Status));

        var total = await orders.CountAsync(ct);
        var items = await orders.OrderByDescending(o => o.PlacedAtUtc).ThenBy(o => o.Id)
            .Skip(query.Page.Skip).Take(query.Page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<Order>> FindManyAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<Order>> ListForDesignsAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => o.CustomerUserId == customerUserId && o.DesignId != null && designIds.Contains(o.DesignId)
                && o.Status != OrderStatus.Cancelled)
            .OrderByDescending(o => o.PlacedAtUtc)
            .ToListAsync(ct);

    public Task<int> CountAwaitingAsync(string customerUserId, CancellationToken ct = default) =>
        db.Set<Order>().CountAsync(o => o.CustomerUserId == customerUserId && Awaiting.Contains(o.Status), ct);

    private static readonly OrderStatus[] RiderStages =
        [OrderStatus.MaterialPickup, OrderStatus.ReadyForPickup, OrderStatus.OutForDelivery, OrderStatus.Rework];

    public async Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => o.Delivery != null && o.Delivery.Method == DeliveryMethod.Delivery)
            .Where(o => RiderStages.Contains(o.Status) || (o.Status == OrderStatus.Paid && o.RequiresMaterialPickup))
            .OrderBy(o => o.UpdatedAtUtc).ThenBy(o => o.Id)
            .Skip(skip)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(ct);

    private static readonly OrderStatus[] MakingStages =
        [OrderStatus.TimelineIssued, OrderStatus.Cutting, OrderStatus.Sewing, OrderStatus.FittingQC];

    public async Task<IReadOnlyList<string>> ListPastCompletionDateAsync(DateOnly before, int limit, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => MakingStages.Contains(o.Status) && o.LateSinceUtc == null
                && (o.RemakeCount == 0 ? o.CompletionDate : o.RemakeDueDate) < before)
            .Where(o => o.Extension == null || o.Extension.Status != ExtensionStatus.Pending)
            .OrderBy(o => o.CompletionDate).ThenBy(o => o.Id)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListInStatusSinceBeforeAsync(
        OrderStatus status, DateTimeOffset before, int limit, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => o.Status == status && o.UpdatedAtUtc < before)
            .OrderBy(o => o.UpdatedAtUtc).ThenBy(o => o.Id)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListQuietAsync(
        OrderStatus status, DateTimeOffset before, int level, int limit, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => o.Status == status && o.UpdatedAtUtc <= before && o.RemindersSent < level)
            .OrderBy(o => o.UpdatedAtUtc).ThenBy(o => o.Id)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(ct);

    private IQueryable<Order> FabricWaiting => db.Set<Order>().AsNoTracking()
        .Where(o => o.FabricReturn != null && o.FabricReturn.CollectedAtUtc == null && o.FabricReturn.ClosedAtUtc == null);

    public async Task<IReadOnlyList<string>> ListFabricReturnsDueAsync(
        DateTimeOffset dueBefore, int level, int limit, CancellationToken ct = default) =>
        await FabricWaiting
            .Where(o => o.FabricReturn!.DueAtUtc <= dueBefore && o.RemindersSent < level)
            .OrderBy(o => o.FabricReturn!.DueAtUtc).ThenBy(o => o.Id)
            .Take(limit)
            .Select(o => o.Id)
            .ToListAsync(ct);

    public Task<string?> FindHeldBackFabricAsync(string tailorUserId, CancellationToken ct = default) =>
        FabricWaiting.Where(o => o.TailorUserId == tailorUserId && o.FabricReturn!.HeldBackAtUtc != null)
            .OrderBy(o => o.FabricReturn!.HeldBackAtUtc)
            .Select(o => o.Id)
            .FirstOrDefaultAsync(ct);

    public async Task<(IReadOnlyList<Order> Items, int Total)> SearchAsync(AdminOrderQuery query, CancellationToken ct = default)
    {
        var orders = db.Set<Order>().AsNoTracking();
        if (query.Statuses is not null) orders = orders.Where(o => query.Statuses.Contains(o.Status));
        if (query.Term is not null)
        {
            var idPart = query.Term.ToUpperInvariant();
            var people = query.PartyUserIds ?? Array.Empty<string>();
            orders = orders.Where(o => o.Id.Contains(idPart)
                || people.Contains(o.CustomerUserId)
                || people.Contains(o.TailorUserId)
                || o.Riders.Any(r => people.Contains(r.RiderUserId)));
        }

        var total = await orders.CountAsync(ct);
        var items = await orders.OrderByDescending(o => o.UpdatedAtUtc).ThenBy(o => o.Id)
            .Skip(query.Page.Skip).Take(query.Page.PageSize)
            .Include(o => o.Riders)
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default) =>
        await db.Set<Order>().AsNoTracking()
            .Where(o => o.CustomerUserId == customerUserId)
            .Select(o => o.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(
        string customerUserId, CancellationToken ct = default)
    {
        var rows = await db.Set<Order>().AsNoTracking()
            .Where(o => o.CustomerUserId == customerUserId && o.Status == OrderStatus.Completed)
            .SelectMany(o => o.Riders.Select(r => r.RiderUserId))
            .GroupBy(riderUserId => riderUserId)
            .Select(g => new { RiderUserId = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.RiderUserId, r => r.Count, StringComparer.Ordinal);
    }
}

/// <summary>The tailors' proof photos, for the shared photo retention sweep.</summary>
internal sealed class OrderPhotoStore(TailorFitDbContext db) : IHandoverPhotoStore
{
    public async Task<IReadOnlyList<HandoverPhoto>> ListAsync(
        DateTimeOffset recordedBefore, HandoverPhotoCursor? after, int limit, CancellationToken ct = default)
    {
        var photos = db.Set<OrderPhoto>().AsNoTracking().Where(p => p.ObjectKey != null && p.TakenAtUtc < recordedBefore);
        if (after is { } cursor)
            photos = photos.Where(p => p.TakenAtUtc > cursor.RecordedAtUtc
                || (p.TakenAtUtc == cursor.RecordedAtUtc && string.Compare(p.Id, cursor.HandoverId) > 0));
        return await photos.OrderBy(p => p.TakenAtUtc).ThenBy(p => p.Id)
            .Take(limit)
            .Select(p => new HandoverPhoto(p.Id, p.OrderId, p.ObjectKey!, p.TakenAtUtc))
            .ToListAsync(ct);
    }

    public Task MarkDeletedAsync(IReadOnlyCollection<string> handoverIds, DateTimeOffset now, CancellationToken ct = default) =>
        db.Set<OrderPhoto>().Where(p => handoverIds.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ObjectKey, (string?)null).SetProperty(p => p.DeletedAtUtc, now), ct);
}
