using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Infrastructure.Persistence;

internal sealed class FabricDamageInvoiceConfiguration : IEntityTypeConfiguration<FabricDamageInvoice>
{
    public void Configure(EntityTypeBuilder<FabricDamageInvoice> builder)
    {
        builder.ToTable("FabricDamageInvoices");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasMaxLength(16);
        builder.Property(i => i.OrderId).HasMaxLength(16);
        builder.Property(i => i.UserId).HasMaxLength(64);
        builder.Property(i => i.PayeeRole).HasConversion<string>().HasMaxLength(16);
        builder.Property(i => i.TripId).HasMaxLength(16);
        builder.Property(i => i.Currency).HasMaxLength(3);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(i => i.Reason).HasMaxLength(FabricDamageInvoice.MaxReasonLength);
        builder.Property(i => i.AgreementVersion).HasMaxLength(40);
        builder.Property(i => i.IssuedByUserId).HasMaxLength(64);
        builder.Property(i => i.PaymentReference).HasMaxLength(FabricDamageInvoice.MaxReferenceLength);
        builder.Property(i => i.SettledByUserId).HasMaxLength(64);
        builder.Property(i => i.WaiveReason).HasMaxLength(FabricDamageInvoice.MaxReasonLength);
        builder.Ignore(i => i.OutstandingMinor);

        // One standing invoice per person per order: a second click never bills them twice. Waive it to issue another.
        builder.HasIndex(i => new { i.OrderId, i.UserId }).IsUnique().HasFilter("\"Status\" <> 'Waived'");
        builder.HasIndex(i => new { i.UserId, i.IssuedAtUtc });
        builder.HasIndex(i => new { i.Status, i.IssuedAtUtc });
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class FabricInvoiceRepository(TailorFitDbContext db) : IFabricInvoiceRepository
{
    private DbSet<FabricDamageInvoice> Invoices => db.Set<FabricDamageInvoice>();

    public Task<FabricDamageInvoice?> FindAsync(string invoiceId, CancellationToken ct = default) =>
        Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct);

    public async Task<IReadOnlyList<FabricDamageInvoice>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
        await Invoices.AsNoTracking().Where(i => i.OrderId == orderId).OrderBy(i => i.IssuedAtUtc).ToListAsync(ct);

    public Task<bool> HasStandingAsync(string orderId, string userId, CancellationToken ct = default) =>
        Invoices.AnyAsync(i => i.OrderId == orderId && i.UserId == userId && i.Status != FabricInvoiceStatus.Waived, ct);

    public async Task<(IReadOnlyList<FabricDamageInvoice> Items, int Total)> SearchAsync(
        string? userId, string? orderId, FabricInvoiceStatus? status, PageRequest page, CancellationToken ct = default)
    {
        var query = Invoices.AsNoTracking();
        if (userId is not null) query = query.Where(i => i.UserId == userId);
        if (orderId is not null) query = query.Where(i => i.OrderId == orderId);
        if (status is not null) query = query.Where(i => i.Status == status);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(i => i.IssuedAtUtc).ThenBy(i => i.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public void Add(FabricDamageInvoice invoice) => Invoices.Add(invoice);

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

/// <summary>An unpaid fabric damage invoice keeps its order's handover photos (T41): they show who held the fabric.</summary>
internal sealed class UnpaidInvoiceHandoverPhotoHold(TailorFitDbContext db) : IHandoverPhotoHold
{
    public async Task<IReadOnlySet<string>> HeldOrderIdsAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
        (await db.Set<FabricDamageInvoice>().AsNoTracking()
            .Where(i => orderIds.Contains(i.OrderId) && i.Status == FabricInvoiceStatus.Unpaid)
            .Select(i => i.OrderId)
            .Distinct()
            .ToListAsync(ct))
        .ToHashSet(StringComparer.Ordinal);
}
