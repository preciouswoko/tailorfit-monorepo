using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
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

var builder = WebApplication.CreateBuilder(args);
builder.AddTailorFitObservability();

var connStr = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required.");

// Building blocks shared by every module
builder.Services.AddDbContext<TailorFitDbContext>(opt => opt.UseNpgsql(connStr));
builder.Services.AddSingleton<IObjectStorage, R2ObjectStorage>();
builder.Services.AddHttpClient(GoogleRoutePlanner.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<IRoutePlanner, GoogleRoutePlanner>();

// Modules (see docs/standards/01-aspnet-core.md)
builder.Services
    .AddIdentityModule(builder.Configuration, builder.Environment)
    .AddAuditModule()
    .AddNotificationModule()
    .AddMeasurementModule()
    .AddSupportModule()
    .AddTailorsModule()
    .AddPricingModule(builder.Configuration)
    .AddComplianceModule()
    .AddRidersModule(builder.Configuration)
    .AddDesignIdeasModule()
    .AddOrdersModule()
    .AddPaymentsModule(builder.Configuration)
    .AddDispatchModule()
    .AddAdminModule();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Caddy is the only ingress in docker-compose, so its X-Forwarded-For is the real client address. ForwardLimit = 1
// makes the middleware read the entry Caddy appended, not anything a client may have sent earlier in the chain.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    options.ForwardLimit = 1;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var authRateLimit = Math.Max(1, builder.Configuration.GetValue("AUTH_RATE_LIMIT_PER_MINUTE", 10));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { error = "Too many sign-in attempts. Try again in a minute." }, ct);
    };

    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authRateLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

var allowedOrigins = (builder.Configuration["ALLOWED_ORIGINS"] ?? "http://localhost:5173,http://localhost")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(opt =>
{
    opt.AddDefaultPolicy(p => p
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

var app = builder.Build();

// Apply PostgreSQL migrations, then seed the bootstrap admin, (Development only) dev users and default pricing
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<TailorFitDbContext>().Database.Migrate();
    await scope.ServiceProvider.SeedIdentityAsync();
    await scope.ServiceProvider.SeedPricingAsync();
}

app.UseForwardedHeaders();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseTailorFitObservability();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "TailorFit.Api", utc = DateTimeOffset.UtcNow }));
app.MapControllers();
app.MapNotificationHub(IdentityModule.HubPath);

app.Run();

/// <summary>Exposed so integration tests can host the API with WebApplicationFactory.</summary>
public partial class Program;
