using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Admin.Contracts;

/// <summary>Counts shown on the admin overview. <see cref="PendingKyc"/> stays 0 until tailor KYC lands (T07).</summary>
public sealed record AdminStatsResponse(UserRoleCounts UsersByRole, int OpenTickets, int PendingKyc);
