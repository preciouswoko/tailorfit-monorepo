using TailorFit.Modules.Admin.Application;

namespace TailorFit.Modules.Admin;

public static class AdminModule
{
    public static IServiceCollection AddAdminModule(this IServiceCollection services)
    {
        services.AddScoped<GetAdminStats>();
        return services;
    }
}
