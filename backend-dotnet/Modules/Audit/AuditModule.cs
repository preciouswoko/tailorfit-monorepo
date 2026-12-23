using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Infrastructure;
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
        services.AddSingleton<IErrorTextMask, PiiErrorTextMask>();
        services.AddScoped<ISystemErrorSink, SystemErrorSink>();
        services.AddScoped<ListSystemErrorLogs>();
        services.AddScoped<GetSystemErrorSummary>();
        services.AddScoped<ResolveSystemErrorLog>();
        services.AddScoped<ReportClientError>();
        services.AddSingleton(sp => new ErrorLogRetention(TimeSpan.FromDays(
            Math.Max(1, sp.GetRequiredService<IConfiguration>().GetValue("ERROR_LOG_RETENTION_DAYS", 30)))));
        services.AddScoped<ErrorLogRetentionSweep>();
        services.AddHostedService<ErrorLogRetentionWorker>();
        services.AddScoped<Identity.Contracts.IAccountErasure, ErrorLogAccountErasure>();
        return services;
    }
}
