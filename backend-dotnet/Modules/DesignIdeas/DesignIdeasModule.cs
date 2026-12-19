using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.Modules.DesignIdeas.Infrastructure;
using TailorFit.Modules.DesignIdeas.Infrastructure.Persistence;

namespace TailorFit.Modules.DesignIdeas;

/// <summary>Design ideas (T38): fabric photo and questions in, catalogue matches and AI concept images out.</summary>
public static class DesignIdeasModule
{
    public static IServiceCollection AddDesignIdeasModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(ModalDesignIdeaWorkerClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IDesignIdeaRepository, DesignIdeaRepository>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, DesignIdeaAccountErasure>();
        services.AddSingleton<IDesignIdeaWorker, ModalDesignIdeaWorkerClient>();
        services.AddSingleton<IDesignIdeaCallbackVerifier, DesignIdeaCallbackVerifier>();
        services.AddScoped<DesignIdeaMapper>();
        services.AddScoped<StartDesignIdea>();
        services.AddScoped<SubmitDesignIdea>();
        services.AddScoped<GetDesignIdea>();
        services.AddScoped<ChooseDesignOption>();
        services.AddScoped<CompleteDesignIdeaJob>();
        services.AddScoped<IDesignIdeas, DesignIdeaLookup>();
        services.AddSingleton(sp => new DesignIdeaRetention(
            Math.Max(1, sp.GetRequiredService<IConfiguration>().GetValue("DESIGN_IDEA_RETENTION_DAYS", Domain.DesignIdea.DefaultRetentionDays))));
        services.AddScoped<DesignIdeaRetentionSweep>();
        services.AddHostedService<DesignIdeaRetentionWorker>();
        return services;
    }
}
