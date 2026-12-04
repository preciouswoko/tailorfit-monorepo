using TailorFit.Modules.Support.Application;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Support.Infrastructure.Persistence;

namespace TailorFit.Modules.Support;

public static class SupportModule
{
    public static IServiceCollection AddSupportModule(this IServiceCollection services)
    {
        services.AddScoped<TicketRepository>();
        services.AddScoped<ITicketRepository>(sp => sp.GetRequiredService<TicketRepository>());
        services.AddScoped<ISupportStats>(sp => sp.GetRequiredService<TicketRepository>());
        services.AddScoped<ListTickets>();
        services.AddScoped<OpenTicket>();
        services.AddScoped<ResolveTicket>();
        return services;
    }
}
