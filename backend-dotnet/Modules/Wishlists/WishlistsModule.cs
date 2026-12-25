using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Wishlists.Application;
using TailorFit.Modules.Wishlists.Infrastructure.Persistence;

namespace TailorFit.Modules.Wishlists;

/// <summary>Wishlists: designs a customer saves, and a link anyone can open to pay for them.</summary>
public static class WishlistsModule
{
    public static IServiceCollection AddWishlistsModule(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new WishlistShareOptions(config["WISHLIST_SHARE_URL"]));
        services.AddScoped<IWishlistRepository, WishlistRepository>();
        services.AddScoped<IAccountErasure, WishlistAccountErasure>();
        services.AddScoped<WishlistItems>();
        services.AddScoped<WishlistMapper>();
        services.AddScoped<GetMyWishlist>();
        services.AddScoped<AddWishlistItem>();
        services.AddScoped<RemoveWishlistItem>();
        services.AddScoped<ReturnWishlistGift>();
        services.AddScoped<ShareWishlist>();
        services.AddScoped<StopSharingWishlist>();
        services.AddScoped<GetSharedWishlist>();
        services.AddScoped<PayForSharedItem>();
        services.AddScoped<GetSharedItemPayment>();
        return services;
    }
}
