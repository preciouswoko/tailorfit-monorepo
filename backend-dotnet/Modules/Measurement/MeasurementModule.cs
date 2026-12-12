using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Infrastructure;
using TailorFit.Modules.Measurement.Infrastructure.Persistence;

namespace TailorFit.Modules.Measurement;

public static class MeasurementModule
{
    public static IServiceCollection AddMeasurementModule(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddScoped<IScanRepository, ScanRepository>();
        services.AddSingleton<IScanWorkerClient, ModalScanWorkerClient>();
        services.AddSingleton<IWebhookSignatureVerifier, HmacWebhookSignatureVerifier>();
        services.AddScoped<CreateScan>();
        services.AddScoped<DispatchScan>();
        services.AddScoped<CompleteScan>();
        services.AddScoped<GetScan>();
        services.AddScoped<ListMyScans>();
        services.AddScoped<DeleteMyScanData>();

        // Scan allowance (T25): free scans per month plus support grants; Premium (from Payments) is unlimited.
        services.AddScoped<IScanQuotaRepository, ScanQuotaRepository>();
        services.AddScoped<ScanQuotaCalculator>();
        services.AddScoped<GetMyScanQuota>();
        services.AddScoped<GetUserScanQuota>();
        services.AddScoped<GrantScanQuota>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMeasurementSetRepository, MeasurementSetRepository>();
        services.AddScoped<IMeasurementSets, MeasurementSetsForOrders>();
        services.AddScoped<ListMyMeasurementSets>();
        services.AddScoped<CreateMeasurementSet>();
        services.AddScoped<GetMyMeasurementSet>();
        services.AddScoped<AddMyMeasurementVersion>();
        services.AddScoped<GetMyMeasurementVersion>();

        // Retake reminders: customers are reminded when their measurements are older than the admin's interval.
        services.AddScoped<IMeasurementReminderRepository, MeasurementReminderRepository>();
        services.AddScoped<GetMyMeasurementReminder>();
        services.AddScoped<SetMyMeasurementReminder>();
        services.AddScoped<GetMeasurementReminderSettings>();
        services.AddScoped<SetMeasurementReminderSettings>();
        services.AddScoped<MeasurementReminderSweep>();
        services.AddHostedService<MeasurementReminderWorker>();
        return services;
    }
}
