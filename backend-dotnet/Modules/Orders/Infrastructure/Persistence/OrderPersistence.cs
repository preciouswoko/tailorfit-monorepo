using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Infrastructure.Persistence;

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
        builder.Property(o => o.Title).HasMaxLength(Order.MaxTitleLength);
        builder.Property(o => o.Currency).HasMaxLength(3);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(o => o.StatusBeforeDispute).HasConversion<string>().HasMaxLength(24);

        builder.HasIndex(o => new { o.CustomerUserId, o.Status });
        builder.HasIndex(o => new { o.TailorUserId, o.Status });
        builder.HasIndex(o => o.DesignId);

        builder.HasMany(o => o.Events).WithOne().HasForeignKey(e => e.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Riders).WithOne().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Events).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(o => o.Riders).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Two racing transitions: only one wins; the other gets 409.
        builder.Property<uint>("Version").IsRowVersion();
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
        builder.Property(e => e.Reason).HasMaxLength(Order.MaxReasonLength);
        builder.HasIndex(e => new { e.OrderId, e.Sequence }).IsUnique();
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
        db.Set<Order>().Include(o => o.Events).Include(o => o.Riders).AsSplitQuery()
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
