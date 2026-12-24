using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Maps;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.BuildingBlocks.Infrastructure.Storage;
using TailorFit.Modules.Admin;
using TailorFit.Modules.Audit;
using TailorFit.Modules.Compliance;
using TailorFit.Modules.DesignIdeas;
using TailorFit.Modules.Dispatch;
using TailorFit.Modules.Identity;
using TailorFit.Modules.Measurement;
using TailorFit.Modules.Notification;
using TailorFit.Modules.Orders;
using TailorFit.Modules.Payments;
using TailorFit.Modules.Pricing;
using TailorFit.Modules.Riders;
using TailorFit.Modules.Support;
using TailorFit.Modules.Tailors;
using TailorFit.Modules.Wishlists;
using Xunit;

namespace TailorFit.Api.Tests.Architecture;

/// <summary>Every controller can be built from the module registrations, with scopes validated.</summary>
public class CompositionTests
{
    [Fact]
    public void All_controllers_resolve_from_module_registrations()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["JWT_SECRET"] = new string('k', 48) })
            .Build();

        var environment = new TestHostEnvironment();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(config)
            .AddSingleton<IHostEnvironment>(environment)
            .AddSingleton<IHostApplicationLifetime, TestApplicationLifetime>();
        services.AddDbContext<TailorFitDbContext>(o => o.UseNpgsql("Host=localhost;Database=unused"));
        services.AddSingleton<IObjectStorage, R2ObjectStorage>();
        services.AddHttpClient();
        services.AddSingleton<IRoutePlanner, GoogleRoutePlanner>();
        services.AddIdentityModule(config, environment).AddAuditModule().AddNotificationModule().AddMeasurementModule().AddSupportModule().AddTailorsModule().AddPricingModule(config).AddComplianceModule().AddDesignIdeasModule().AddOrdersModule().AddPaymentsModule(config).AddRidersModule(config).AddDispatchModule().AddWishlistsModule(config).AddAdminModule();

        var controllerTypes = typeof(TailorFitDbContext).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();
        foreach (var type in controllerTypes)
            services.AddScoped(type);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        Assert.Equal(63, controllerTypes.Count);
        foreach (var type in controllerTypes)
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(type));
    }

    private sealed class TestApplicationLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "TailorFit.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
