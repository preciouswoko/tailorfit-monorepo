using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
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
        builder.Property(p => p.PayerName).HasMaxLength(GuestPayer.MaxNameLength);
        builder.Property(p => p.PayerEmail).HasMaxLength(GuestPayer.MaxEmailLength);
        builder.Ignore(p => p.IsFromGuest);
        builder.Property(p => p.Provider).HasMaxLength(32);
        builder.Property(p => p.Reference).HasMaxLength(64);
        builder.Property(p => p.Currency).HasMaxLength(3);
        builder.Property(p => p.TaxAccount).HasMaxLength(48);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.ProviderTransactionId).HasMaxLength(64);
        builder.Property(p => p.AuthorizationUrl).HasMaxLength(500);
        builder.Property(p => p.FailureReason).HasMaxLength(Payment.MaxFailureReasonLength);
        builder.Property(p => p.WishlistGiftId).HasMaxLength(16);
        builder.Property(p => p.IsFromWishlistGift).HasDefaultValue(false);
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

internal sealed class PayoutConfiguration : IEntityTypeConfiguration<Payout>
{
    public void Configure(EntityTypeBuilder<Payout> builder)
    {
        builder.ToTable("Payouts");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.UserId).HasMaxLength(64);
        builder.Property(p => p.PayeeRole).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Purpose).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.OrderId).HasMaxLength(16);
        builder.Property(p => p.TripId).HasMaxLength(16);
        builder.Property(p => p.EarningKey).HasMaxLength(48);
        builder.Property(p => p.Currency).HasMaxLength(3);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Reference).HasMaxLength(50);
        builder.Property(p => p.PayoutAccountId).HasMaxLength(16);
        builder.Property(p => p.RecipientCode).HasMaxLength(64);
        builder.Property(p => p.ProviderTransferCode).HasMaxLength(64);
        builder.Property(p => p.BlockedReason).HasMaxLength(Payout.MaxReasonLength);
        builder.Property(p => p.HoldReason).HasMaxLength(Payout.MaxReasonLength);
        builder.Property(p => p.FailureReason).HasMaxLength(Payout.MaxReasonLength);
        builder.HasIndex(p => p.EarningKey).IsUnique();
        builder.HasIndex(p => p.Reference).IsUnique();
        builder.HasIndex(p => new { p.Status, p.UpdatedAtUtc });
        builder.HasIndex(p => new { p.UserId, p.CreatedAtUtc });
        builder.HasIndex(p => p.OrderId);

        // Two worker runs picking the same payout: only one starts the transfer.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasMaxLength(16);
        builder.Property(r => r.OrderId).HasMaxLength(16);
        builder.Property(r => r.PaymentId).HasMaxLength(16);
        builder.Property(r => r.PaymentReference).HasMaxLength(64);
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.IdempotencyKey).HasMaxLength(64);
        builder.Property(r => r.TaxAccount).HasMaxLength(48);
        builder.Property(r => r.Currency).HasMaxLength(3);
        builder.Property(r => r.Reason).HasMaxLength(Refund.MaxReasonLength);
        builder.Property(r => r.RequestedByUserId).HasMaxLength(64);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.ProviderRefundId).HasMaxLength(64);
        builder.Property(r => r.FailureReason).HasMaxLength(Refund.MaxReasonLength);
        builder.HasIndex(r => r.IdempotencyKey).IsUnique();
        builder.HasIndex(r => new { r.Status, r.UpdatedAtUtc });
        builder.HasIndex(r => r.OrderId);
        builder.HasIndex(r => r.PaymentReference);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PayoutAccountConfiguration : IEntityTypeConfiguration<PayoutAccount>
{
    public void Configure(EntityTypeBuilder<PayoutAccount> builder)
    {
        builder.ToTable("PayoutAccounts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasMaxLength(16);
        builder.Property(a => a.UserId).HasMaxLength(64);
        builder.Property(a => a.BankCode).HasMaxLength(10);
        builder.Property(a => a.BankName).HasMaxLength(100);
        builder.Property(a => a.AccountNumber).HasMaxLength(10);
        builder.Property(a => a.AccountName).HasMaxLength(150);
        builder.Property(a => a.RecipientCode).HasMaxLength(64);
        builder.Property(a => a.Currency).HasMaxLength(3);
        builder.Ignore(a => a.MaskedAccountNumber);
        builder.HasIndex(a => a.UserId).IsUnique();
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class PayoutControlConfiguration : IEntityTypeConfiguration<PayoutControl>
{
    public void Configure(EntityTypeBuilder<PayoutControl> builder)
    {
        builder.ToTable("PayoutControls");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasMaxLength(16);
        builder.Property(c => c.Reason).HasMaxLength(PayoutControl.MaxReasonLength);
        builder.Property(c => c.ChangedByUserId).HasMaxLength(64);
        builder.Property(c => c.TailorAdvanceChangedByUserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasData(new { Id = PayoutControl.SingletonId, IsFrozen = false, TailorAdvanceBps = PayoutControl.DefaultTailorAdvanceBps });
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

internal sealed class PayoutRepository(TailorFitDbContext db) : IPayoutRepository
{
    private static readonly RefundStatus[] OpenRefund = [RefundStatus.Sending, RefundStatus.Pending];

    public async Task<PayoutControl> GetControlAsync(CancellationToken ct = default)
    {
        var control = await db.Set<PayoutControl>().FirstOrDefaultAsync(c => c.Id == PayoutControl.SingletonId, ct);
        if (control is not null) return control;
        control = PayoutControl.Default();
        db.Set<PayoutControl>().Add(control);
        return control;
    }

    public Task<PayoutAccount?> FindAccountAsync(string userId, CancellationToken ct = default) =>
        db.Set<PayoutAccount>().FirstOrDefaultAsync(a => a.UserId == userId, ct);

    public Task<Payout?> FindPayoutAsync(string payoutId, CancellationToken ct = default) =>
        db.Set<Payout>().FirstOrDefaultAsync(p => p.Id == payoutId, ct);

    public Task<Payout?> FindPayoutByReferenceAsync(string reference, CancellationToken ct = default) =>
        db.Set<Payout>().FirstOrDefaultAsync(p => p.Reference == reference, ct);

    public async Task<(IReadOnlyList<Payout> Items, int Total)> SearchPayoutsAsync(
        string? userId, PayoutStatus? status, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Set<Payout>().AsNoTracking();
        if (userId is not null) query = query.Where(p => p.UserId == userId);
        if (status is not null) query = query.Where(p => p.Status == status);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(p => p.CreatedAtUtc).ThenBy(p => p.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<string>> ListPayoutIdsAsync(
        IReadOnlyCollection<PayoutStatus> statuses, DateTimeOffset before, int limit, int skip = 0, CancellationToken ct = default) =>
        await db.Set<Payout>().AsNoTracking()
            .Where(p => statuses.Contains(p.Status) && p.UpdatedAtUtc <= before)
            .OrderBy(p => p.UpdatedAtUtc).ThenBy(p => p.Id)
            .Skip(skip).Take(limit).Select(p => p.Id).ToListAsync(ct);

    public Task<Refund?> FindRefundAsync(string refundId, CancellationToken ct = default) =>
        db.Set<Refund>().FirstOrDefaultAsync(r => r.Id == refundId, ct);

    public async Task<(IReadOnlyList<Refund> Items, int Total)> SearchRefundsAsync(
        string? orderId, RefundStatus? status, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Set<Refund>().AsNoTracking();
        if (orderId is not null) query = query.Where(r => r.OrderId == orderId);
        if (status is not null) query = query.Where(r => r.Status == status);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<PayoutTotalRow>> PayoutTotalsAsync(CancellationToken ct = default)
    {
        var rows = await db.Set<Payout>().AsNoTracking()
            .GroupBy(p => new { p.PayeeRole, p.Status })
            .Select(g => new { g.Key.PayeeRole, g.Key.Status, Amount = g.Sum(p => p.AmountMinor), Count = g.Count() })
            .ToListAsync(ct);
        return rows.Select(r => new PayoutTotalRow(r.PayeeRole, r.Status, r.Amount, r.Count)).ToList();
    }

    public async Task<RefundTotals> RefundTotalsAsync(DateTimeOffset since, CancellationToken ct = default)
    {
        var refunds = db.Set<Refund>().AsNoTracking();
        var recent = refunds.Where(r => r.CreatedAtUtc >= since && r.Status != RefundStatus.Failed);
        var recentMinor = await recent.SumAsync(r => r.AmountMinor, ct);
        var recentCount = await recent.CountAsync(ct);
        var inFlight = await refunds.CountAsync(r => r.Status == RefundStatus.Queued || OpenRefund.Contains(r.Status), ct);
        var failed = await refunds.CountAsync(r => r.Status == RefundStatus.Failed, ct);
        return new RefundTotals(recentMinor, recentCount, inFlight, failed);
    }

    public async Task<IReadOnlyList<Refund>> ListRefundsForOrderAsync(string orderId, CancellationToken ct = default) =>
        await db.Set<Refund>().AsNoTracking().Where(r => r.OrderId == orderId).OrderBy(r => r.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<Payout>> ListPayoutsForOrderAsync(string orderId, CancellationToken ct = default) =>
        await db.Set<Payout>().AsNoTracking().Where(p => p.OrderId == orderId).OrderBy(p => p.CreatedAtUtc).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListRefundIdsAsync(
        IReadOnlyCollection<RefundStatus> statuses, DateTimeOffset before, int limit, int skip = 0, CancellationToken ct = default) =>
        await db.Set<Refund>().AsNoTracking()
            .Where(r => statuses.Contains(r.Status) && r.UpdatedAtUtc <= before)
            .OrderBy(r => r.UpdatedAtUtc).ThenBy(r => r.Id)
            .Skip(skip).Take(limit).Select(r => r.Id).ToListAsync(ct);

    public async Task<IReadOnlyList<string>> ListOpenRefundIdsForPaymentAsync(string paymentReference, CancellationToken ct = default) =>
        await db.Set<Refund>().AsNoTracking()
            .Where(r => r.PaymentReference == paymentReference && OpenRefund.Contains(r.Status))
            .Select(r => r.Id).ToListAsync(ct);

    public async Task<long> QueuedRefundEscrowAsync(string orderId, CancellationToken ct = default) =>
        await db.Set<Refund>().Where(r => r.OrderId == orderId && r.Status == RefundStatus.Queued).SumAsync(r => r.EscrowMinor, ct);

    public async Task<long> RefundedEscrowForPaymentAsync(string paymentId, CancellationToken ct = default) =>
        await db.Set<Refund>().Where(r => r.PaymentId == paymentId && r.Status != RefundStatus.Failed).SumAsync(r => r.EscrowMinor, ct);

    public Task<bool> RefundExistsAsync(string idempotencyKey, CancellationToken ct = default) =>
        db.Set<Refund>().AnyAsync(r => r.IdempotencyKey == idempotencyKey, ct);

    public async Task<long> RefundedTaxAsync(string paymentId, CancellationToken ct = default) =>
        await db.Set<Refund>().Where(r => r.PaymentId == paymentId && r.Status != RefundStatus.Failed).SumAsync(r => r.TaxMinor, ct);

    public async Task<T> WithOrderLockAsync<T>(string orderId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is not null)
            return await action(ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({orderId}))", ct);
        var result = await action(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task LockTailorDebtAsync(string tailorUserId, CancellationToken ct = default)
    {
        if (!db.Database.IsRelational() || db.Database.CurrentTransaction is null) return;
        var key = $"debt:{tailorUserId}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))", ct);
    }

    public void Add(PayoutAccount account) => db.Set<PayoutAccount>().Add(account);
    public void Add(Payout payout) => db.Set<Payout>().Add(payout);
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

internal sealed class LedgerQueries(TailorFitDbContext db) : ILedgerQueries
{
    public async Task<long> AccountBalanceAsync(string account, CancellationToken ct = default) =>
        await db.Set<LedgerEntry>().Where(e => e.Account == account).SumAsync(e => e.AmountMinor, ct);

    public async Task<IReadOnlyList<(LedgerTransaction Transaction, LedgerEntry Entry)>> EntriesForAccountAsync(
        string account, int limit, CancellationToken ct = default)
    {
        var entries = await db.Set<LedgerEntry>().AsNoTracking()
            .Where(e => e.Account == account).OrderByDescending(e => e.Id).Take(limit).ToListAsync(ct);
        var ids = entries.Select(e => e.TransactionId).Distinct().ToList();
        var transactions = await db.Set<LedgerTransaction>().AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        return entries.Select(e => (transactions[e.TransactionId], e)).ToList();
    }

    public async Task<IReadOnlyList<(string Account, long Balance, DateTimeOffset LastMovementAtUtc)>> PositiveBalancesAsync(
        string accountPrefix, int limit, CancellationToken ct = default)
    {
        var rows = await (
                from e in db.Set<LedgerEntry>().AsNoTracking()
                join t in db.Set<LedgerTransaction>().AsNoTracking() on e.TransactionId equals t.Id
                where e.Account.StartsWith(accountPrefix)
                group new { e.AmountMinor, t.CreatedAtUtc } by e.Account into g
                where g.Sum(x => x.AmountMinor) > 0
                orderby g.Sum(x => x.AmountMinor) descending
                select new { Account = g.Key, Balance = g.Sum(x => x.AmountMinor), LastMovementAtUtc = g.Max(x => x.CreatedAtUtc) })
            .Take(limit)
            .ToListAsync(ct);
        return rows.Select(r => (r.Account, r.Balance, r.LastMovementAtUtc)).ToList();
    }

    public async Task<long> EscrowDebitsAsync(string orderId, LedgerTransactionKind kind, CancellationToken ct = default)
    {
        var account = LedgerAccounts.Escrow(orderId);
        return await db.Set<LedgerTransaction>()
            .Where(t => t.OrderId == orderId && t.Kind == kind)
            .SelectMany(t => t.Entries)
            .Where(e => e.Account == account)
            .SumAsync(e => e.AmountMinor, ct);
    }

    public async Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct = default)
    {
        if (keys.Count == 0) return new HashSet<string>();
        return (await db.Set<LedgerTransaction>().Where(t => keys.Contains(t.IdempotencyKey)).Select(t => t.IdempotencyKey).ToListAsync(ct))
            .ToHashSet();
    }

    public async Task<IReadOnlyList<string>> OrdersHoldingEscrowAsync(int limit, int skip = 0, CancellationToken ct = default)
    {
        var accounts = await db.Set<LedgerEntry>()
            .Where(e => e.Account.StartsWith(LedgerAccounts.EscrowPrefix))
            .GroupBy(e => e.Account)
            .Where(g => g.Sum(e => e.AmountMinor) < 0)
            .OrderBy(g => g.Min(e => e.Id))
            .Skip(skip)
            .Take(limit)
            .Select(g => g.Key)
            .ToListAsync(ct);
        return accounts.Select(a => LedgerAccounts.OrderIdOfEscrow(a)!).ToList();
    }

    public async Task<(long HeldMinor, int Orders)> EscrowTotalsAsync(CancellationToken ct = default)
    {
        var balances = db.Set<LedgerEntry>()
            .Where(e => e.Account.StartsWith(LedgerAccounts.EscrowPrefix))
            .GroupBy(e => e.Account)
            .Select(g => -g.Sum(e => e.AmountMinor));
        var held = await balances.Where(b => b > 0).SumAsync(b => (long?)b, ct) ?? 0;
        var orders = await balances.CountAsync(b => b > 0, ct);
        return (held, orders);
    }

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

        var captured = await db.Set<LedgerTransaction>()
            .Where(t => t.Kind == LedgerTransactionKind.PaymentCaptured && t.OrderId != null)
            .SelectMany(t => t.Entries.Where(e => e.Account.StartsWith(LedgerAccounts.EscrowPrefix)), (t, e) => new { t.OrderId, e.AmountMinor })
            .GroupBy(x => x.OrderId)
            .Select(g => new { OrderId = g.Key!, Captured = -g.Sum(x => x.AmountMinor) })
            .ToListAsync(ct);

        var queued = await db.Set<Refund>().Where(r => r.Status == RefundStatus.Queued && r.Kind != RefundKind.WishlistGift)
            .GroupBy(r => r.OrderId).Select(g => new { OrderId = g.Key, Escrow = g.Sum(r => r.EscrowMinor) }).ToListAsync(ct);

        var payables = await db.Set<LedgerEntry>()
            .Where(e => e.Account.StartsWith(LedgerAccounts.PayablePrefix))
            .GroupBy(e => e.Account)
            .Select(g => new { Account = g.Key, Balance = -g.Sum(e => e.AmountMinor) })
            .ToListAsync(ct);

        var unpaid = new[] { PayoutStatus.Queued, PayoutStatus.Held, PayoutStatus.Failed };
        var owed = await db.Set<Payout>().Where(p => unpaid.Contains(p.Status))
            .GroupBy(p => p.UserId).Select(g => new { UserId = g.Key, Owed = g.Sum(p => p.AmountMinor) }).ToListAsync(ct);

        return new ReconciliationData(
            payments, transactions, escrow.Select(b => (LedgerAccounts.OrderIdOfEscrow(b.Account)!, b.Balance)).ToList(),
            captured.Select(c => (c.OrderId, c.Captured)).ToList(),
            queued.Select(q => (q.OrderId, q.Escrow)).ToList(),
            payables.Select(p => (p.Account[LedgerAccounts.PayablePrefix.Length..], p.Balance)).ToList(),
            owed.Select(o => (o.UserId, o.Owed)).ToList());
    }
}

internal sealed class TailorDebtReminderConfiguration : IEntityTypeConfiguration<TailorDebtReminder>
{
    public void Configure(EntityTypeBuilder<TailorDebtReminder> builder)
    {
        builder.ToTable("TailorDebtReminders");
        builder.HasKey(r => r.TailorUserId);
        builder.Property(r => r.TailorUserId).HasMaxLength(64);
    }
}

internal sealed class TailorDebtReminders(TailorFitDbContext db) : ITailorDebtReminders
{
    public async Task<IReadOnlyDictionary<string, DateTimeOffset>> LastSentAsync(
        IReadOnlyCollection<string> tailorUserIds, CancellationToken ct = default) =>
        await db.Set<TailorDebtReminder>().AsNoTracking()
            .Where(r => tailorUserIds.Contains(r.TailorUserId))
            .ToDictionaryAsync(r => r.TailorUserId, r => r.LastSentAtUtc, ct);

    public async Task RecordSentAsync(string tailorUserId, DateTimeOffset now, CancellationToken ct = default)
    {
        var reminder = await db.Set<TailorDebtReminder>().FirstOrDefaultAsync(r => r.TailorUserId == tailorUserId, ct);
        if (reminder is null) db.Set<TailorDebtReminder>().Add(TailorDebtReminder.Create(tailorUserId, now));
        else reminder.SentAgain(now);
        await db.SaveChangesAsync(ct);
    }
}
