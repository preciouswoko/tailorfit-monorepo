using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Infrastructure.Persistence;

namespace TailorFit.Modules.Compliance;

/// <summary>Due diligence: next of kin, guarantors and their investigation, and the blacklist.</summary>
public static class ComplianceModule
{
    public static IServiceCollection AddComplianceModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<INextOfKinRepository, NextOfKinRepository>();
        services.AddScoped<IGuarantorRepository, GuarantorRepository>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, ComplianceAccountErasure>();
        services.AddScoped<IBlacklistRepository, BlacklistRepository>();

        services.AddScoped<IBlacklist, BlacklistChecker>();
        services.AddScoped<DueDiligenceAssessor>();
        services.AddScoped<IDueDiligence>(sp => sp.GetRequiredService<DueDiligenceAssessor>());
        services.AddScoped<GuarantorChecks>();
        services.AddScoped<AdminGuarantorMapper>();

        services.AddScoped<GetMyDueDiligence>();
        services.AddScoped<GetUserDueDiligence>();
        services.AddScoped<SaveNextOfKin>();
        services.AddScoped<AddGuarantor>();
        services.AddScoped<ChangeGuarantor>();
        services.AddScoped<RemoveGuarantor>();
        services.AddScoped<ListGuarantorsForReview>();
        services.AddScoped<VerifyGuarantor>();
        services.AddScoped<RejectGuarantor>();
        services.AddScoped<AddBlacklistEntry>();
        services.AddScoped<ListBlacklistEntries>();
        services.AddScoped<LiftBlacklistEntry>();
        return services;
    }
}
