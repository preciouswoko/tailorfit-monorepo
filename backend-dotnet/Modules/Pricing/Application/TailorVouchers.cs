using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Pricing.Application;

/// <summary>The signed-in tailor's own codes, newest first, with how often each was used.</summary>
public sealed class ListTailorVouchers(IVoucherRepository vouchers, TimeProvider clock)
{
    public async Task<PagedResponse<TailorVoucherResponse>> HandleAsync(string tailorUserId, PageRequest page, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var (items, total) = await vouchers.SearchAsync(new VoucherSearch(TailorUserId: tailorUserId), page, ct);
        var totals = await vouchers.TotalsAsync(items.Select(v => v.Id).ToList(), ct);
        return new PagedResponse<TailorVoucherResponse>(
            items.Select(v => v.ToTailors(totals.GetValueOrDefault(v.Id), now)).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>A tailor adds a code for orders with them. They pay for it: the discount comes out of their share.</summary>
public sealed class CreateTailorVoucher(VoucherIssuer issuer, IVoucherRepository vouchers, ITailorDirectory tailors, TimeProvider clock)
{
    public const int MaxActive = 20;

    public async Task<Result<TailorVoucherResponse>> HandleAsync(
        string tailorUserId, CreateTailorVoucherRequest request, CancellationToken ct = default)
    {
        if (VoucherIssuer.ParseKind(request.Kind) is not { } kind) return Error.Validation(VoucherIssuer.UnknownKind);
        if (await tailors.FindByUserAsync(tailorUserId, ct) is not { } tailor)
            return Error.Conflict("Set up your business profile before you create discount codes.");

        var now = clock.GetUtcNow();
        if (await vouchers.CountActiveForTailorAsync(tailorUserId, now, ct) >= MaxActive)
            return Error.Conflict($"You can have up to {MaxActive} active codes. Stop one to add another.");

        var draft = new VoucherDraft(
            request.Code, request.Description, kind, request.PercentBps, request.AmountMinor, request.MaxDiscountMinor,
            request.MinOrderMinor ?? 0, now, request.ExpiresAtUtc?.ToUniversalTime(), request.MaxUses, request.MaxUsesPerCustomer ?? 1,
            request.Listed, "Created by the tailor");
        var issued = await issuer.IssueAsync(draft, tailorUserId, now, new VoucherTailor(tailor.TailorId, tailor.UserId), ct);
        return issued.IsSuccess ? issued.Value!.ToTailors(null, now) : issued.Error!;
    }
}

/// <summary>A tailor stops one of their codes from now. Orders already placed keep their discount.</summary>
public sealed class StopTailorVoucher(IVoucherRepository vouchers, TimeProvider clock)
{
    public async Task<Result<TailorVoucherResponse>> HandleAsync(string tailorUserId, string voucherId, CancellationToken ct = default)
    {
        var voucher = await vouchers.FindAsync(voucherId, ct);
        if (voucher is null || voucher.TailorUserId != tailorUserId) return Error.NotFound();
        if (voucher.StoppedAtUtc is not null) return Error.Conflict("This code is already stopped.");

        var now = clock.GetUtcNow();
        voucher.Stop(tailorUserId, "Stopped by the tailor", now);
        if (!await vouchers.TrySaveChangesAsync(ct)) return Error.Conflict("The code changed meanwhile. Reload and try again.");
        return voucher.ToTailors((await vouchers.TotalsAsync([voucher.Id], ct)).GetValueOrDefault(voucher.Id), now);
    }
}
