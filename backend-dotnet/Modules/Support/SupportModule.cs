using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Dispatch.Contracts;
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
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, SupportAccountErasure>();
        services.AddScoped<IHandoverPhotoHold, OpenTicketHandoverPhotoHold>();
        services.AddScoped<ListTickets>();
        services.AddScoped<OpenTicket>();
        services.AddScoped<ISupportDesk, SupportDesk>();
        services.AddScoped<ResolveTicket>();
        services.AddScoped<ReopenTicket>();
        services.AddScoped<SearchTickets>();
        services.AddScoped<GetAdminTicket>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }
}
