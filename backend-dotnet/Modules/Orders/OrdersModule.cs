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
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<OrderStateMachine>();
        services.AddScoped<IOrderWorkflow, OrderWorkflow>();
        services.AddScoped<GetOrderTimeline>();
        services.AddScoped<TransitionOrder>();
        return services;
    }
}
