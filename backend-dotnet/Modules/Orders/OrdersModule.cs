using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Infrastructure.Persistence;

namespace TailorFit.Modules.Orders;

/// <summary>Orders: the state machine, the event log and the timeline every party on an order reads.</summary>
public static class OrdersModule
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton<TailorFit.BuildingBlocks.Application.TailorFitMetrics>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IOrderQueries, OrderQueries>();
        services.AddScoped<Tailors.Contracts.IDesignPhotoUse, OrderDesignPhotoUse>();
        services.AddScoped<OrderDesignPhotos>();
        services.AddScoped<ICustomRequestRepository, CustomRequestRepository>();
        services.AddScoped<IDesignReviewRepository, DesignReviewRepository>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, OrdersAccountErasure>();
        services.AddScoped<SubmitOrderReview>();
        services.AddScoped<GetMyOrderReview>();
        services.AddScoped<ManageReviewPhotos>();
        services.AddScoped<ListDesignReviews>();
        services.AddScoped<ListAdminReviews>();
        services.AddScoped<ModerateAdminReview>();
        services.AddScoped<DeleteAdminReview>();
        services.AddScoped<ICustomRequestQueries, CustomRequestQueries>();
        services.AddScoped<DesignSpecs>();
        services.AddScoped<CustomRequestMapper>();
        services.AddScoped<CreateCustomRequest>();
        services.AddScoped<ManageCustomRequestPhotos>();
        services.AddScoped<PublishCustomRequest>();
        services.AddScoped<ListMyCustomRequests>();
        services.AddScoped<GetCustomRequestDetail>();
        services.AddScoped<CloseCustomRequest>();
        services.AddScoped<ListTailorCustomRequestBoard>();
        services.AddScoped<SubmitCustomQuote>();
        services.AddScoped<WithdrawCustomQuote>();
        services.AddScoped<OrderDetailMapper>();
        services.AddScoped<PlaceOrder>();
        services.AddScoped<GetOrder>();
        services.AddScoped<ListMyOrders>();
        services.AddScoped<ListAdminOrders>();
        services.AddScoped<GetAdminOrder>();
        services.AddScoped<OrderStateMachine>();
        services.AddScoped<IOrderWorkflow, OrderWorkflow>();
        services.AddScoped<ICustomerDesignOrders, CustomerDesignOrders>();
        services.AddScoped<GetOrderTimeline>();
        services.AddScoped<CollectionCodes>();
        services.AddScoped<OrderTimelines>();
        services.AddScoped<OrderPhotoUploads>();
        services.AddScoped<IFabricReturns, FabricReturns>();
        services.AddScoped<AddFabricReturnPhoto>();
        services.AddScoped<ChangeFabricReturn>();
        services.AddScoped<IHandoverPhotoStore, OrderPhotoStore>();
        services.AddScoped<TransitionOrder>();
        services.AddScoped<ConfirmReceipt>();
        services.AddScoped<RequestCompletionExtension>();
        services.AddScoped<AnswerCompletionExtension>();
        services.AddScoped<FileItemClaim>();
        services.AddScoped<LateOrderSweep>();
        services.AddScoped<StalledOrderSweep>();
        services.AddScoped<FabricReturnSweep>();
        services.AddHostedService<Infrastructure.OrderDeadlineWorker>();
        services.AddScoped<IScanFaults, ScanFaults>();
        services.AddScoped<IOrderStatusChangedHandler, ScanRemakeNotice>();
        services.AddScoped<IOrderStatusChangedHandler, ReleaseFreeTripsOnCancel>();
        services.AddScoped<IOrderStatusChangedHandler, ReleaseVoucherOnCancel>();
        services.AddScoped<IOrderStatusChangedHandler, ReopenCustomRequestOnCancel>();
        return services;
    }
}
