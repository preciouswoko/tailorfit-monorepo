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
        services.AddScoped<ListTailorsForReview>();
        services.AddScoped<GetTailorForReview>();
        services.AddScoped<VerifyTailor>();
        services.AddScoped<RejectTailor>();
        return services;
    }
}
