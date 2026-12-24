using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Infrastructure.Persistence;

namespace TailorFit.Modules.Tailors;

public static class TailorsModule
{
    public static IServiceCollection AddTailorsModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ITailorProfileRepository, TailorProfileRepository>();
        services.AddScoped<ITailorDirectory, TailorDirectory>();
        services.AddScoped<TailorMapper>();

        services.AddScoped<GetMyTailorProfile>();
        services.AddScoped<SaveMyTailorProfile>();
        services.AddScoped<RequestTailorPhotoUpload>();
        services.AddScoped<RemoveTailorPhoto>();
        services.AddScoped<RequestKycDocumentUpload>();
        services.AddScoped<RemoveKycDocument>();
        services.AddScoped<SubmitForVerification>();
        services.AddScoped<BrowseTailors>();
        services.AddScoped<GetTailor>();
        services.AddScoped<TailorBlacklistScreen>();
        services.AddScoped<ITailorMatchingRepository, TailorMatchingRepository>();
        services.AddScoped<MatchTailors>();
        services.AddScoped<ITailorMatchingService>(sp => sp.GetRequiredService<MatchTailors>());
        services.AddScoped<GetTailorMatchingSettings>();
        services.AddScoped<SaveTailorMatchingSettings>();
        services.AddScoped<ListTailorsForReview>();
        services.AddScoped<GetTailorForReview>();
        services.AddScoped<VerifyTailor>();
        services.AddScoped<RejectTailor>();
        services.AddScoped<AdminTailorUploads>();

        services.AddScoped<IDesignRepository, DesignRepository>();
        services.AddScoped<IDesignCatalogue, DesignCatalogue>();
        services.AddScoped<IDesignSuggestionPool, DesignSuggestionPool>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, TailorAccountErasure>();
        services.AddScoped<IDesignSuggestions, SuggestDesigns>();
        services.AddScoped<DesignMapper>();
        services.AddScoped<MyDesigns>();
        services.AddScoped<ListMyDesigns>();
        services.AddScoped<GetMyDesign>();
        services.AddScoped<CreateDesign>();
        services.AddScoped<UpdateDesign>();
        services.AddScoped<ArchiveDesign>();
        services.AddScoped<PublishDesign>();
        services.AddScoped<UnpublishDesign>();
        services.AddScoped<RequestDesignPhotoUpload>();
        services.AddScoped<RemoveDesignPhoto>();
        services.AddScoped<RequestDesignVideoUpload>();
        services.AddScoped<RemoveDesignVideo>();
        services.AddScoped<BrowseDesigns>();
        services.AddScoped<ListBestSellers>();
        services.AddScoped<ListTailorDesigns>();
        services.AddScoped<GetDesign>();
        return services;
    }
}
