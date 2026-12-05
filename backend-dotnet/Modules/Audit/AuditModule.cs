using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Infrastructure.Persistence;

namespace TailorFit.Modules.Audit;

/// <summary>Append-only audit of admin decisions. Other modules write through <see cref="IAuditLog"/> only.</summary>
public static class AuditModule
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<GetAuditEntries>();
        return services;
    }
}
