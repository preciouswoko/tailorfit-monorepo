using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Infrastructure.Persistence;

namespace TailorFit.Modules.Audit;

/// <summary>Append-only audit of admin decisions and persisted system error logs.</summary>
public static class AuditModule
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<GetAuditEntries>();
        services.AddScoped<ISystemErrorRepository, SystemErrorRepository>();
        services.AddScoped<ISystemErrorSink, SystemErrorSink>();
        services.AddScoped<ListSystemErrorLogs>();
        services.AddScoped<GetSystemErrorSummary>();
        services.AddScoped<ResolveSystemErrorLog>();
        services.AddScoped<ReportClientError>();
        return services;
    }
}
