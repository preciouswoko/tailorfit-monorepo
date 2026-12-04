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

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IMeasurementSetRepository, MeasurementSetRepository>();
        services.AddScoped<IMeasurementSets, MeasurementSetsForOrders>();
        services.AddScoped<ListMyMeasurementSets>();
        services.AddScoped<CreateMeasurementSet>();
        services.AddScoped<GetMyMeasurementSet>();
        services.AddScoped<AddMyMeasurementVersion>();
        services.AddScoped<GetMyMeasurementVersion>();
        return services;
    }
}
