using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Pricing.Application;

public interface IVoucherRepository
{
    /// <summary>By its normalized code, tracked.</summary>
    Task<Voucher?> FindByCodeAsync(string code, CancellationToken ct = default);

    Task<Voucher?> FindAsync(string voucherId, CancellationToken ct = default);

    /// <summary>
    /// What to offer a customer now, soonest expiry first, untracked: TailorFit's listed codes and the codes they saved.
    /// With <paramref name="tailorId"/>, also that tailor's listed codes, and no other tailor's.
    /// </summary>
    Task<IReadOnlyList<Voucher>> ListOfferedAsync(string customerUserId, string? tailorId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>The slots this customer holds (not released), by voucher.</summary>
    Task<ILookup<string, int>> SlotsHeldAsync(string customerUserId, IReadOnlyCollection<string> voucherIds, CancellationToken ct = default);

    Task<bool> IsSavedAsync(string voucherId, string customerUserId, CancellationToken ct = default);

    /// <summary>The voucher use an order still holds, tracked.</summary>
    Task<VoucherUse?> FindHeldForOrderAsync(string orderId, CancellationToken ct = default);

    Task<(IReadOnlyList<Voucher> Items, int Total)> SearchAsync(VoucherSearch search, PageRequest page, CancellationToken ct = default);

    /// <summary>Uses and money given away (not released), by voucher. Vouchers never used are left out.</summary>
    Task<IReadOnlyDictionary<string, VoucherTotals>> TotalsAsync(IReadOnlyCollection<string> voucherIds, CancellationToken ct = default);

    Task<int> CountActiveForTailorAsync(string tailorUserId, DateTimeOffset now, CancellationToken ct = default);

    void Add(Voucher voucher);

    void Add(VoucherUse use);

    void Add(SavedVoucher saved);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <param name="FromTailors">True for tailors' codes, false for TailorFit's, null for both.</param>
public sealed record VoucherSearch(string? CodePart = null, bool? FromTailors = null, string? TailorUserId = null);

public sealed record VoucherTotals(int Uses, long DiscountMinor);

/// <summary>Finds a voucher by code and checks that this customer can use it now.</summary>
public sealed class VoucherLookup(IVoucherRepository vouchers)
{
    public async Task<Result<Voucher>> FindUsableAsync(string customerUserId, string? code, DateTimeOffset now, CancellationToken ct = default)
    {
        var voucher = VoucherCode.IsValid(code) ? await vouchers.FindByCodeAsync(VoucherCode.Normalize(code), ct) : null;
        if (voucher is null) return Error.Validation(VoucherMessages.Unknown);
        var held = (await vouchers.SlotsHeldAsync(customerUserId, [voucher.Id], ct))[voucher.Id].Count();
        return voucher.RefusalFor(held, now) is { } refusal ? Error.Validation(refusal) : voucher;
    }
}

/// <summary>Records and returns vouchers for orders. See <see cref="IVouchers"/>.</summary>
public sealed class Vouchers(IVoucherRepository vouchers, TimeProvider clock) : IVouchers
{
    public async Task<Result<bool>> StageAsync(string customerUserId, string orderId, AppliedVoucher applied, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var voucher = await vouchers.FindAsync(applied.VoucherId, ct);
        if (voucher is null) return Error.Validation(VoucherMessages.Unknown);

        var held = (await vouchers.SlotsHeldAsync(customerUserId, [voucher.Id], ct))[voucher.Id].ToHashSet();
        if (voucher.RefusalFor(held.Count, now) is { } refusal) return Error.Validation(refusal);

        voucher.Take();
        var slot = Enumerable.Range(1, voucher.MaxUsesPerCustomer).First(s => !held.Contains(s));
        vouchers.Add(VoucherUse.Create(voucher.Id, orderId, customerUserId, slot, applied.DiscountMinor, now));
        return true;
    }

    public async Task ReleaseAsync(string orderId, CancellationToken ct = default)
    {
        // A limited voucher can change under us (another checkout); read again and retry.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await vouchers.FindHeldForOrderAsync(orderId, ct) is not { } use) return;
            use.Release(clock.GetUtcNow());
            (await vouchers.FindAsync(use.VoucherId, ct))?.GiveBack();
            if (await vouchers.TrySaveChangesAsync(ct)) return;
        }
        throw new InvalidOperationException($"The voucher for order {orderId} could not be given back.");
    }
}

internal static class VoucherMapper
{
    public static MyVoucherResponse ToMine(this Voucher v, int usesByCustomer, string? tailorName) => new(
        v.Id, v.Code, v.Description, v.Kind.ToString(), v.PercentBps, v.AmountMinor, v.MaxDiscountMinor, v.MinOrderMinor, v.Currency,
        v.ExpiresAtUtc, v.MaxUsesPerCustomer - usesByCustomer, v.TailorId, tailorName);

    public static VoucherResponse ToResponse(this Voucher v, VoucherTotals? totals) => new(
        v.Id, v.Code, v.Description, v.Kind.ToString(), v.PercentBps, v.AmountMinor, v.MaxDiscountMinor, v.MinOrderMinor, v.Currency,
        v.StartsAtUtc, v.ExpiresAtUtc, v.MaxUses, v.MaxUsesPerCustomer, v.Listed, totals?.Uses ?? 0, totals?.DiscountMinor ?? 0,
        v.Reason, v.CreatedByUserId, v.CreatedAtUtc, v.StoppedAtUtc, v.StoppedByUserId, v.StopReason, v.TailorId, v.TailorUserId);

    public static TailorVoucherResponse ToTailors(this Voucher v, VoucherTotals? totals, DateTimeOffset now) => new(
        v.Id, v.Code, v.Description, v.Kind.ToString(), v.PercentBps, v.AmountMinor, v.MaxDiscountMinor, v.MinOrderMinor, v.Currency,
        v.ExpiresAtUtc, v.MaxUses, v.MaxUsesPerCustomer, v.Listed, totals?.Uses ?? 0, totals?.DiscountMinor ?? 0, v.CreatedAtUtc,
        v.StoppedAtUtc is not null ? "Stopped" : v.RefusalFor(0, now) is null ? "Active" : "Ended");
}

/// <summary>The business name of the tailor behind a voucher, for customers.</summary>
public sealed class VoucherTailorNames(ITailorDirectory tailors)
{
    public async Task<string?> FindAsync(Voucher voucher, CancellationToken ct = default) =>
        voucher.TailorUserId is null ? null : (await tailors.FindLocationAsync(voucher.TailorUserId, ct))?.BusinessName;
}

/// <summary>
/// The vouchers a customer can use now: those shown to everyone and the codes they saved. At a checkout, pass the
/// tailor: their listed codes join in and other tailors' codes, which wouldn't work, are left out.
/// </summary>
public sealed class ListMyVouchers(IVoucherRepository vouchers, VoucherTailorNames tailorNames, TimeProvider clock)
{
    public async Task<IReadOnlyList<MyVoucherResponse>> HandleAsync(string customerUserId, string? tailorId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var offered = await vouchers.ListOfferedAsync(customerUserId, string.IsNullOrWhiteSpace(tailorId) ? null : tailorId.Trim(), now, ct);
        var held = await vouchers.SlotsHeldAsync(customerUserId, offered.Select(v => v.Id).ToList(), ct);
        var mine = new List<MyVoucherResponse>();
        foreach (var voucher in offered)
        {
            var uses = held[voucher.Id].Count();
            if (voucher.RefusalFor(uses, now) is null) mine.Add(voucher.ToMine(uses, await tailorNames.FindAsync(voucher, ct)));
        }
        return mine;
    }
}

/// <summary>A customer types in a code they were given; it joins their vouchers. Saving it again changes nothing.</summary>
public sealed class SaveMyVoucher(IVoucherRepository vouchers, VoucherLookup lookup, VoucherTailorNames tailorNames, TimeProvider clock)
{
    public async Task<Result<MyVoucherResponse>> HandleAsync(string customerUserId, SaveVoucherRequest request, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var found = await lookup.FindUsableAsync(customerUserId, request.Code, now, ct);
        if (!found.IsSuccess) return found.Error!;
        var voucher = found.Value!;
        var uses = (await vouchers.SlotsHeldAsync(customerUserId, [voucher.Id], ct))[voucher.Id].Count();

        if (!await vouchers.IsSavedAsync(voucher.Id, customerUserId, ct))
        {
            vouchers.Add(SavedVoucher.Create(voucher.Id, customerUserId, now));
            // Losing this save to a double tap is fine: the other request saved the same row.
            await vouchers.TrySaveChangesAsync(ct);
        }
        return voucher.ToMine(uses, await tailorNames.FindAsync(voucher, ct));
    }
}

public sealed class ListVouchers(IVoucherRepository vouchers)
{
    public async Task<PagedResponse<VoucherResponse>> HandleAsync(string? code, bool? fromTailors, PageRequest page, CancellationToken ct = default)
    {
        var (items, total) = await vouchers.SearchAsync(
            new VoucherSearch(string.IsNullOrWhiteSpace(code) ? null : VoucherCode.Normalize(code), fromTailors), page, ct);
        var totals = await vouchers.TotalsAsync(items.Select(v => v.Id).ToList(), ct);
        return new PagedResponse<VoucherResponse>(
            items.Select(v => v.ToResponse(totals.GetValueOrDefault(v.Id))).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Checks and saves a new voucher, whoever gives it. Codes are unique across TailorFit and every tailor.</summary>
public sealed class VoucherIssuer(IVoucherRepository vouchers)
{
    private const string CodeTaken = "That code is already taken. Choose a different one.";

    public async Task<Result<Voucher>> IssueAsync(
        VoucherDraft draft, string byUserId, DateTimeOffset now, VoucherTailor? tailor, CancellationToken ct = default)
    {
        if (draft.Validate(now) is { } problem) return Error.Validation(problem);
        if (await vouchers.FindByCodeAsync(VoucherCode.Normalize(draft.Code), ct) is not null) return Error.Conflict(CodeTaken);

        var voucher = Voucher.Create(draft, byUserId, now, tailor);
        vouchers.Add(voucher);
        return await vouchers.TrySaveChangesAsync(ct) ? voucher : Error.Conflict(CodeTaken);
    }

    /// <summary>The kind by name, or null when there is no such kind.</summary>
    public static VoucherKind? ParseKind(string? kind) =>
        Enum.GetNames<VoucherKind>().FirstOrDefault(n => string.Equals(n, kind?.Trim(), StringComparison.OrdinalIgnoreCase)) is { } name
            ? Enum.Parse<VoucherKind>(name)
            : null;

    public const string UnknownKind = "kind must be Percent or Amount.";
}

/// <summary>An admin adds one of TailorFit's own vouchers (audit-logged).</summary>
public sealed class CreateVoucher(VoucherIssuer issuer, IAuditLog audit, TimeProvider clock)
{

    public async Task<Result<VoucherResponse>> HandleAsync(string adminUserId, CreateVoucherRequest request, CancellationToken ct = default)
    {
        if (VoucherIssuer.ParseKind(request.Kind) is not { } kind) return Error.Validation(VoucherIssuer.UnknownKind);

        var now = clock.GetUtcNow();
        var draft = new VoucherDraft(
            request.Code, request.Description, kind, request.PercentBps, request.AmountMinor, request.MaxDiscountMinor,
            request.MinOrderMinor ?? 0, request.StartsAtUtc?.ToUniversalTime() ?? now, request.ExpiresAtUtc?.ToUniversalTime(), request.MaxUses,
            request.MaxUsesPerCustomer ?? 1, request.Listed, request.Reason);
        var issued = await issuer.IssueAsync(draft, adminUserId, now, tailor: null, ct);
        if (!issued.IsSuccess) return issued.Error!;
        var voucher = issued.Value!;

        await audit.RecordAsync(adminUserId, AuditActions.VoucherCreated, AuditSubjectTypes.Voucher, voucher.Id,
            $"code={voucher.Code}; kind={voucher.Kind}; percentBps={voucher.PercentBps}; amountMinor={voucher.AmountMinor}; " +
            $"maxUses={voucher.MaxUses}; expires={voucher.ExpiresAtUtc:O}; reason={voucher.Reason}", ct);
        return voucher.ToResponse(null);
    }
}

/// <summary>An admin stops any voucher, a tailor's too, from now (audit-logged). Orders already placed keep their discount.</summary>
public sealed class StopVoucher(IVoucherRepository vouchers, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<VoucherResponse>> HandleAsync(
        string adminUserId, string voucherId, StopVoucherRequest request, CancellationToken ct = default)
    {
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");
        var voucher = await vouchers.FindAsync(voucherId, ct);
        if (voucher is null) return Error.NotFound();
        if (voucher.StoppedAtUtc is not null) return Error.Conflict("This voucher is already stopped.");

        voucher.Stop(adminUserId, request.Reason!, clock.GetUtcNow());
        if (!await vouchers.TrySaveChangesAsync(ct)) return Error.Conflict("The voucher changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.VoucherStopped, AuditSubjectTypes.Voucher, voucher.Id,
            $"code={voucher.Code}; reason={voucher.StopReason}", ct);
        return voucher.ToResponse((await vouchers.TotalsAsync([voucher.Id], ct)).GetValueOrDefault(voucher.Id));
    }
}
