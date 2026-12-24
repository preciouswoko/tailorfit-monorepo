using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Infrastructure;
using TailorFit.Modules.Identity.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Infrastructure.Security;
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
                    },
                    OnTokenValidated = AdminTokenValidation.RefreshAsync
                };
            });
        services.AddAuthorization(options => options.AddTailorFitAdminPolicies());

        services.AddScoped<UserRepository>();
        services.AddScoped<IUserRepository>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IUserDirectory>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IPasswordResetTokenRepository, PasswordResetTokenRepository>();
        services.AddScoped<IConsentRepository, ConsentRepository>();
        services.AddScoped<IProfileChangeLogRepository, ProfileChangeLogRepository>();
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
        services.AddScoped<RequestProfilePhotoUpload>();
        services.AddScoped<RemoveProfilePhoto>();
        services.AddScoped<ChangePassword>();
        services.AddScoped<ListAdminStaff>();
        services.AddScoped<CreateAdminStaff>();
        services.AddScoped<UpdateAdminStaff>();
        services.AddScoped<SetAdminStaffSuspension>();
        services.AddScoped<ResetAdminStaffPassword>();
        services.AddScoped<GrantConsent>();
        services.AddScoped<WithdrawConsent>();
        services.AddScoped<IConsentRegistry, ConsentRegistry>();
        services.AddScoped<IdentitySeeder>();

        // Terms and conditions (T04a): versioned documents, acceptance at sign-up, and a gate on every other call.
        services.AddMemoryCache();
        services.AddScoped<ILegalDocumentRepository, LegalDocumentRepository>();
        services.AddScoped<ITermsAcceptanceRepository, TermsAcceptanceRepository>();
        services.AddScoped<CurrentLegalDocuments>();
        services.AddScoped<TermsGate>();
        services.AddScoped<GetCurrentLegalDocuments>();
        services.AddScoped<GetMyTermsStatus>();
        services.AddScoped<AcceptTerms>();
        services.AddScoped<PublishLegalDocument>();
        services.AddScoped<ListLegalDocuments>();
        services.AddScoped<ListTermsAcceptances>();
        services.AddScoped<IFabricLiabilityAgreements, FabricLiabilityAgreements>();
        services.AddScoped<ListUsers>();
        services.AddScoped<GetAdminUser>();
        services.AddScoped<LegalDocumentSeeder>();
        services.AddScoped<TermsGateFilter>();
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add(new TemporaryPasswordFilter());
            options.Filters.AddService<TermsGateFilter>();
        });

        // Account security (T08a): devices, geo-tagged events, sign-in codes, alerts and dormancy.
        services.AddHttpContextAccessor();
        services.AddSingleton<IIpGeolocator, HeaderIpGeolocator>();
        services.AddSingleton(new AccountSecurityOptions(
            TimeSpan.FromDays(Math.Max(1, config.GetValue("DORMANT_AFTER_DAYS", 90))),
            bool.TryParse(config["SIGN_IN_ALLOW_WHEN_CODE_EMAIL_FAILS"], out var allowWithoutCode) && allowWithoutCode));
        services.AddScoped<IKnownDeviceRepository, KnownDeviceRepository>();
        services.AddScoped<ISecurityEventRepository, SecurityEventRepository>();
        services.AddScoped<ILoginChallengeRepository, LoginChallengeRepository>();
        services.AddScoped<IDormancyQueries, DormancyQueries>();
        services.AddScoped<IPasswordThrottleRepository, PasswordThrottleRepository>();
        services.AddScoped<PasswordAttempts>();
        services.AddScoped<AccountActivity>();
        services.AddScoped<LoginChallenges>();
        services.AddScoped<VerifyLogin>();
        services.AddScoped<ListMyDevices>();
        services.AddScoped<RemoveMyDevice>();
        services.AddScoped<SignOutEverywhere>();
        services.AddScoped<ListSecurityEvents>();
        services.AddScoped<GetUserSecurityOverview>();
        services.AddScoped<AccountSecuritySweep>();
        services.AddScoped<ISecurityEvents, SecurityEvents>();
        services.AddScoped<IAccountStatus, AccountStatus>();
        services.AddHostedService<AccountSecurityWorker>();

        // Account deletion (T41b): requested in the app, erased after a cooling-off period by every module's IAccountErasure.
        services.AddSingleton(new AccountDeletionOptions(
            TimeSpan.FromDays(Math.Max(0, config.GetValue("ACCOUNT_DELETION_COOLING_OFF_DAYS", 14))),
            AccountDeletionOptions.DefaultRetainedFor));
        services.AddScoped<IAccountDeletionStore, AccountDeletionStore>();
        services.AddScoped<AccountDeletionBlockers>();
        services.AddScoped<GetAccountDeletionStatus>();
        services.AddScoped<RequestAccountDeletion>();
        services.AddScoped<CancelAccountDeletion>();
        services.AddScoped<AccountDeletionSweep>();
        services.AddHostedService<AccountDeletionWorker>();
        return services;
    }

    public static async Task SeedIdentityAsync(this IServiceProvider scopedServices, CancellationToken ct = default)
    {
        await scopedServices.GetRequiredService<IdentitySeeder>().SeedAsync(ct);
        await scopedServices.GetRequiredService<LegalDocumentSeeder>().SeedAsync(ct);
    }
}
