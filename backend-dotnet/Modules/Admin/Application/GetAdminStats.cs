using TailorFit.Modules.Admin.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Support.Contracts;

namespace TailorFit.Modules.Admin.Application;

/// <summary>
/// Composes read-only counts from the owning modules. Each count comes through a public contract so the
/// Admin module never reads Identity or Support tables directly.
/// </summary>
public sealed class GetAdminStats(IUserDirectory users, ISupportStats support)
{
    public async Task<AdminStatsResponse> HandleAsync(CancellationToken ct = default)
    {
        var usersByRole = await users.CountByRoleAsync(ct);
        var openTickets = await support.CountOpenAsync(ct);

        return new AdminStatsResponse(usersByRole, openTickets, PendingKyc: 0);
    }
}
