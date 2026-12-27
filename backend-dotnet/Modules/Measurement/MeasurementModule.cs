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
        services.AddMetrics();
        services.TryAddSingleton<TailorFit.BuildingBlocks.Application.TailorFitMetrics>();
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

        // Scans the worker never answered for, or whose photos never arrived, are failed and their slot given back.
        services.AddSingleton(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return new ScanTimeouts(
                Math.Clamp(config.GetValue("SCAN_PROCESSING_TIMEOUT_MINUTES", ScanTimeouts.DefaultProcessingMinutes), 5, 240),
                Math.Clamp(config.GetValue("SCAN_UPLOAD_TIMEOUT_MINUTES", ScanTimeouts.DefaultUploadMinutes), 20, 24 * 60));
        });
        services.AddScoped<StaleScanSweep>();
        services.AddScoped<IScanPhotoRetentionStore, ScanPhotoRetentionStore>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, MeasurementAccountErasure>();
        services.AddScoped<ScanPhotoRetentionSweep>();
        services.AddHostedService<StaleScanWorker>();

        // Scan allowance (T25): free scans per month plus support grants; Premium (from Payments) is unlimited.
        services.AddScoped<IScanQuotaRepository, ScanQuotaRepository>();
        services.AddScoped<ScanQuotaCalculator>();
        services.AddScoped<GetMyScanQuota>();
        services.AddScoped<GetUserScanQuota>();
        services.AddScoped<GrantScanQuota>();
        services.AddScoped<SetUserMonthlyScanLimit>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMeasurementSetRepository, MeasurementSetRepository>();
        services.AddScoped<IMeasurementSets, MeasurementSetsForOrders>();
        services.AddScoped<ListMyMeasurementSets>();
        services.AddScoped<CreateMeasurementSet>();
        services.AddScoped<GetMyMeasurementSet>();
        services.AddScoped<UpdateMeasurementSet>();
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
