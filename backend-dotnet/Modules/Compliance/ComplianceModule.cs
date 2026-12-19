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
        services.AddScoped<ICustomerKycRepository, CustomerKycRepository>();
        services.AddScoped<IKycConfirmationAttachmentRepository, KycConfirmationAttachmentRepository>();

        services.AddScoped<IBlacklist, BlacklistChecker>();
        services.AddScoped<DueDiligenceAssessor>();
        services.AddScoped<IDueDiligence>(sp => sp.GetRequiredService<DueDiligenceAssessor>());
        services.AddScoped<GuarantorChecks>();
        services.AddScoped<AdminGuarantorMapper>();
        services.AddScoped<CustomerKycMapper>();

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

        services.AddScoped<GetMyCustomerKyc>();
        services.AddScoped<SaveMyCustomerKyc>();
        services.AddScoped<UploadMyCustomerKycDocument>();
        services.AddScoped<DeleteMyCustomerKycDocument>();
        services.AddScoped<SubmitMyCustomerKyc>();
        services.AddScoped<ListCustomerKycForReview>();
        services.AddScoped<GetCustomerKycForReview>();
        services.AddScoped<VerifyCustomerKyc>();
        services.AddScoped<RejectCustomerKyc>();
        services.AddScoped<ListKycConfirmations>();
        services.AddScoped<RequestKycConfirmationUpload>();
        services.AddScoped<DeleteKycConfirmation>();
        return services;
    }
}
