using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Infrastructure.Persistence;

internal sealed class PremiumSettingsConfiguration : IEntityTypeConfiguration<PremiumSettings>
{
    public void Configure(EntityTypeBuilder<PremiumSettings> builder)
    {
        builder.ToTable("PremiumSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(16);
        builder.Property(s => s.Currency).HasMaxLength(3);
        builder.Property(s => s.ProviderPlanCode).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(s => s.UpdatedByUserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PremiumSubscriptionConfiguration : IEntityTypeConfiguration<PremiumSubscription>
{
    public void Configure(EntityTypeBuilder<PremiumSubscription> builder)
    {
        builder.ToTable("PremiumSubscriptions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(16);
        builder.Property(s => s.UserId).HasMaxLength(64);
        builder.Property(s => s.Provider).HasMaxLength(32);
        builder.Property(s => s.PendingCheckoutReference).HasMaxLength(64);
        builder.Property(s => s.PlanCode).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(s => s.ProviderCustomerCode).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(s => s.ProviderCustomerId).HasMaxLength(32);
        builder.Property(s => s.ProviderSubscriptionCode).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(s => s.ProviderEmailToken).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(s => s.ProviderStatus).HasMaxLength(32);
        builder.Ignore(s => s.RenewsAutomatically);
        builder.Ignore(s => s.PremiumUntil);

        builder.HasIndex(s => s.UserId).IsUnique();
        builder.HasIndex(s => s.PendingCheckoutReference).IsUnique().HasFilter("\"PendingCheckoutReference\" IS NOT NULL");
        builder.HasIndex(s => s.ProviderSubscriptionCode);
        builder.HasIndex(s => s.ProviderCustomerCode);
        builder.HasIndex(s => s.ProviderCustomerId);

        // A webhook, the customer's status check and an admin sync touching the same subscription: one write wins.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class SubscriptionChargeConfiguration : IEntityTypeConfiguration<SubscriptionCharge>
{
    public void Configure(EntityTypeBuilder<SubscriptionCharge> builder)
    {
        builder.ToTable("SubscriptionCharges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasMaxLength(16);
        builder.Property(c => c.SubscriptionId).HasMaxLength(16);
        builder.Property(c => c.UserId).HasMaxLength(64);
        builder.Property(c => c.Provider).HasMaxLength(32);
        builder.Property(c => c.Reference).HasMaxLength(100);
        builder.Property(c => c.ProviderTransactionId).HasMaxLength(64);
        builder.Property(c => c.PlanCode).HasMaxLength(PremiumSubscription.MaxCodeLength);
        builder.Property(c => c.Currency).HasMaxLength(3);
        builder.HasIndex(c => c.Reference).IsUnique();
        builder.HasIndex(c => new { c.UserId, c.PaidAtUtc });
    }
}

internal sealed class PremiumRepository(TailorFitDbContext db) : IPremiumRepository
{
    private DbSet<PremiumSubscription> Subscriptions => db.Set<PremiumSubscription>();

    public async Task<PremiumSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var settings = await db.Set<PremiumSettings>().FirstOrDefaultAsync(s => s.Id == PremiumSettings.SingletonId, ct);
        if (settings is not null) return settings;
        settings = PremiumSettings.Default(DateTimeOffset.UtcNow);
        db.Set<PremiumSettings>().Add(settings);
        return settings;
    }

    public async Task<PremiumSettings> ReadSettingsAsync(CancellationToken ct = default) =>
        await db.Set<PremiumSettings>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == PremiumSettings.SingletonId, ct)
        ?? PremiumSettings.Default(DateTimeOffset.UtcNow);

    public Task<PremiumSubscription?> FindByUserAsync(string userId, CancellationToken ct = default) =>
        Subscriptions.FirstOrDefaultAsync(s => s.UserId == userId, ct);

    public Task<PremiumSubscription?> FindByCheckoutReferenceAsync(string reference, CancellationToken ct = default) =>
        Subscriptions.FirstOrDefaultAsync(s => s.PendingCheckoutReference == reference, ct);

    public Task<PremiumSubscription?> FindBySubscriptionCodeAsync(string code, CancellationToken ct = default) =>
        Subscriptions.FirstOrDefaultAsync(s => s.ProviderSubscriptionCode == code, ct);

    public async Task<PremiumSubscription?> FindByProviderCustomerAsync(string? customerCode, string? customerId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerCode) && string.IsNullOrWhiteSpace(customerId)) return null;
        return await Subscriptions
            .Where(s => (customerCode != null && s.ProviderCustomerCode == customerCode) || (customerId != null && s.ProviderCustomerId == customerId))
            .OrderByDescending(s => s.UpdatedAtUtc)
            .FirstOrDefaultAsync(ct);
    }

    public Task<bool> ChargeExistsAsync(string reference, CancellationToken ct = default) =>
        db.Set<SubscriptionCharge>().AnyAsync(c => c.Reference == reference, ct);

    public async Task<IReadOnlyList<SubscriptionCharge>> ListChargesAsync(string userId, CancellationToken ct = default) =>
        await db.Set<SubscriptionCharge>().AsNoTracking().Where(c => c.UserId == userId).OrderByDescending(c => c.PaidAtUtc).ToListAsync(ct);

    public void Add(PremiumSubscription subscription) => Subscriptions.Add(subscription);

    public void Add(SubscriptionCharge charge) => db.Set<SubscriptionCharge>().Add(charge);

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
