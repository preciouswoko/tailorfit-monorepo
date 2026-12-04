using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Admin.Contracts;

/// <summary>Counts shown on the admin overview. <see cref="PendingKyc"/> counts tailor profiles awaiting review.</summary>
public sealed record AdminStatsResponse(UserRoleCounts UsersByRole, int OpenTickets, int PendingKyc);
