using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Infrastructure.Persistence;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.OrderId).HasMaxLength(16);
        builder.Property(p => p.CustomerUserId).HasMaxLength(64);
        builder.Property(p => p.Provider).HasMaxLength(32);
        builder.Property(p => p.Reference).HasMaxLength(64);
        builder.Property(p => p.Currency).HasMaxLength(3);
        builder.Property(p => p.TaxAccount).HasMaxLength(48);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.ProviderTransactionId).HasMaxLength(64);
        builder.Property(p => p.AuthorizationUrl).HasMaxLength(500);
        builder.Property(p => p.FailureReason).HasMaxLength(Payment.MaxFailureReasonLength);
        builder.HasIndex(p => p.Reference).IsUnique();
        builder.HasIndex(p => new { p.OrderId, p.Status });

        // A webhook and a status check settling the same payment at once: only one write wins.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class LedgerTransactionConfiguration : IEntityTypeConfiguration<LedgerTransaction>
{
    public void Configure(EntityTypeBuilder<LedgerTransaction> builder)
    {
        builder.ToTable("LedgerTransactions");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasMaxLength(32);
        builder.Property(t => t.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(t => t.IdempotencyKey).HasMaxLength(LedgerTransaction.MaxIdempotencyKeyLength);
        builder.Property(t => t.OrderId).HasMaxLength(16);
        builder.Property(t => t.PaymentId).HasMaxLength(16);
        builder.Property(t => t.Currency).HasMaxLength(3);
        builder.Property(t => t.Description).HasMaxLength(300);
        builder.HasIndex(t => t.IdempotencyKey).IsUnique();
        builder.HasIndex(t => t.OrderId);
        builder.HasIndex(t => t.PaymentId);
        builder.HasMany(t => t.Entries).WithOne().HasForeignKey(e => e.TransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(t => t.Entries).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("LedgerEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).UseIdentityAlwaysColumn();
        builder.Property(e => e.TransactionId).HasMaxLength(32);
        builder.Property(e => e.Account).HasMaxLength(64);
        builder.HasIndex(e => e.Account);
    }
}

internal sealed class PaymentRepository(TailorFitDbContext db) : IPaymentRepository
{
    public Task<Payment?> FindByReferenceAsync(string reference, CancellationToken ct = default) =>
        db.Set<Payment>().FirstOrDefaultAsync(p => p.Reference == reference, ct);

    public async Task<IReadOnlyList<Payment>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
        await db.Set<Payment>().AsNoTracking().Where(p => p.OrderId == orderId).OrderBy(p => p.CreatedAtUtc).ToListAsync(ct);

    public Task<bool> HasSucceededAsync(string orderId, CancellationToken ct = default) =>
        db.Set<Payment>().AnyAsync(p => p.OrderId == orderId && p.Status == PaymentStatus.Succeeded, ct);

    public void Add(Payment payment) => db.Set<Payment>().Add(payment);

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

internal sealed class LedgerQueries(TailorFitDbContext db) : ILedgerQueries
{
    public async Task<long> EscrowBalanceAsync(string orderId, CancellationToken ct = default)
    {
        var account = LedgerAccounts.Escrow(orderId);
        return -await db.Set<LedgerEntry>().Where(e => e.Account == account).SumAsync(e => e.AmountMinor, ct);
    }

    public async Task<IReadOnlyList<(LedgerTransaction Transaction, LedgerEntry Entry)>> EntriesForOrderAsync(string orderId, CancellationToken ct = default)
    {
        var transactions = await db.Set<LedgerTransaction>().AsNoTracking().Include(t => t.Entries)
            .Where(t => t.OrderId == orderId).OrderBy(t => t.CreatedAtUtc).ToListAsync(ct);
        return transactions.SelectMany(t => t.Entries.OrderBy(e => e.Id).Select(e => (t, e))).ToList();
    }

    public async Task<ReconciliationData> LoadForReconciliationAsync(CancellationToken ct = default)
    {
        var payments = await db.Set<Payment>().AsNoTracking().ToListAsync(ct);

        var sums = await db.Set<LedgerEntry>()
            .GroupBy(e => e.TransactionId)
            .Select(g => new
            {
                TransactionId = g.Key,
                Sum = g.Sum(e => e.AmountMinor),
                Debits = g.Where(e => e.AmountMinor > 0).Sum(e => e.AmountMinor),
                TaxCredits = -g.Where(e => e.Account.StartsWith(LedgerAccounts.TaxPrefix)).Sum(e => e.AmountMinor)
            })
            .ToListAsync(ct);
        var headers = await db.Set<LedgerTransaction>().AsNoTracking()
            .Select(t => new { t.Id, t.Kind, t.PaymentId }).ToListAsync(ct);
        var sumById = sums.ToDictionary(s => s.TransactionId);
        var transactions = headers.Select(h =>
        {
            var s = sumById.GetValueOrDefault(h.Id);
            return (h.Id, h.Kind.ToString(), h.PaymentId, s?.Sum ?? 0, s?.Debits ?? 0, s?.TaxCredits ?? 0);
        }).ToList();

        var escrow = await db.Set<LedgerEntry>()
            .Where(e => e.Account.StartsWith(LedgerAccounts.EscrowPrefix))
            .GroupBy(e => e.Account)
            .Select(g => new { Account = g.Key, Balance = -g.Sum(e => e.AmountMinor) })
            .ToListAsync(ct);

        return new ReconciliationData(
            payments, transactions, escrow.Select(b => (LedgerAccounts.OrderIdOfEscrow(b.Account)!, b.Balance)).ToList());
    }
}
