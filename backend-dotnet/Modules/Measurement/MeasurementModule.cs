using TailorFit.Modules.Measurement.Application;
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
        return services;
    }
}
