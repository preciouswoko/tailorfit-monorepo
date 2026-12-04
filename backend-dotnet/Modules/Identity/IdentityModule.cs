using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Infrastructure;
using TailorFit.Modules.Identity.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Infrastructure.Seeding;

namespace TailorFit.Modules.Identity;

public static class IdentityModule
{
    /// <summary>SignalR clients send the JWT as a query string; only accepted on this hub path.</summary>
    public const string HubPath = "/hubs/tailorfit";

    public static IServiceCollection AddIdentityModule(
        this IServiceCollection services,
        IConfiguration config,
        IHostEnvironment environment)
    {
        var jwt = JwtOptions.FromConfiguration(config, environment.IsDevelopment());
        services.AddSingleton(jwt);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opt =>
            {
                opt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret))
                };
                opt.Events = new JwtBearerEvents
                {
                    OnMessageReceived = ctx =>
                    {
                        var accessToken = ctx.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(accessToken) && ctx.HttpContext.Request.Path.StartsWithSegments(HubPath))
                            ctx.Token = accessToken;
                        return Task.CompletedTask;
                    }
                };
            });
        services.AddAuthorization();

        services.AddScoped<UserRepository>();
        services.AddScoped<IUserRepository>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IUserDirectory>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IConsentRepository, ConsentRepository>();
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PasswordResetOptions(config["PASSWORD_RESET_URL"]));

        services.AddScoped<SessionIssuer>();
        services.AddScoped<RegisterUser>();
        services.AddScoped<LoginUser>();
        services.AddScoped<RefreshSession>();
        services.AddScoped<Logout>();
        services.AddScoped<RequestPasswordReset>();
        services.AddScoped<ResetPassword>();
        services.AddScoped<GetMyProfile>();
        services.AddScoped<UpdateMyProfile>();
        services.AddScoped<GrantConsent>();
        services.AddScoped<WithdrawConsent>();
        services.AddScoped<IConsentRegistry, ConsentRegistry>();
        services.AddScoped<IdentitySeeder>();
        return services;
    }

    public static Task SeedIdentityAsync(this IServiceProvider scopedServices, CancellationToken ct = default) =>
        scopedServices.GetRequiredService<IdentitySeeder>().SeedAsync(ct);
}
