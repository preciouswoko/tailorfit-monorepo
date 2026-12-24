using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Infrastructure;
using TailorFit.Modules.Dispatch.Infrastructure.Persistence;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Dispatch;

/// <summary>Rider trips for each order (fabric run and garment run), offered to the nearest free rider one at a time.</summary>
public static class DispatchModule
{
    public static IServiceCollection AddDispatchModule(this IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton<TailorFit.BuildingBlocks.Application.TailorFitMetrics>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IDeliveryLegRepository, DeliveryLegRepository>();
        services.AddScoped<RiderMatcher>();
        services.AddScoped<LegDispatcher>();
        services.AddScoped<LegPlanner>();
        services.AddScoped<TripCompletedPublisher>();
        services.AddScoped<ICompletedTrips, CompletedTrips>();
        services.AddScoped<IFabricCustody, FabricCustody>();
        services.AddScoped<OrderDispatchListener>();
        services.AddScoped<IOrderStatusChangedHandler>(sp => sp.GetRequiredService<OrderDispatchListener>());
        services.AddScoped<DispatchSweep>();

        // Handover proof and live tracking (T21).
        services.AddMemoryCache();
        services.AddScoped<TripEtaCalculator>();
        services.AddScoped<HandoverFollowUp>();
        services.AddScoped<ICustomerHandoverSettingsRepository, CustomerHandoverSettingsRepository>();
        services.AddScoped<HandoverPinPolicy>();
        services.AddScoped<ICollectionCodeSetting>(sp => sp.GetRequiredService<HandoverPinPolicy>());
        services.AddScoped<GetMyHandoverPin>();
        services.AddScoped<SetMyHandoverPin>();
        services.AddScoped<RequestHandoverPhotoUpload>();
        services.AddScoped<ConfirmHandover>();
        services.AddScoped<ReportCustomerUnavailable>();
        services.AddScoped<RescheduleTrip>();
        services.AddScoped<TripStops>();
        services.AddScoped<GetMyTrip>();
        services.AddScoped<GetOrderTracking>();
        services.AddScoped<IRiderLocationListener, RiderLocationBroadcaster>();

        services.AddScoped<ListMyTripOffers>();
        services.AddScoped<AcceptTripOffer>();
        services.AddScoped<DeclineTripOffer>();
        services.AddScoped<ListMyTrips>();
        services.AddScoped<ListTrips>();
        services.AddScoped<GetTrip>();
        services.AddScoped<ReassignTrip>();
        services.AddScoped<RiderRelease>();
        services.AddScoped<ListGoodsToPassOn>();

        // Handover photo retention (T41): 90 days after the order ends, unless another module holds it.
        services.AddScoped<IHandoverPhotoStore, HandoverPhotoStore>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, DispatchAccountErasure>();
        services.AddScoped<HandoverPhotoRetentionSweep>();
        services.AddHostedService<HandoverPhotoRetentionWorker>();

        services.AddHostedService<DispatchWorker>();
        return services;
    }
}
