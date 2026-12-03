using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.BuildingBlocks.Infrastructure.Storage;
using TailorFit.Modules.Identity;
using TailorFit.Modules.Measurement;
using TailorFit.Modules.Notification;
using TailorFit.Modules.Pricing;
using TailorFit.Modules.Support;
using TailorFit.Modules.Tailors;

var builder = WebApplication.CreateBuilder(args);

var connStr = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required.");

// Building blocks shared by every module
builder.Services.AddDbContext<TailorFitDbContext>(opt => opt.UseNpgsql(connStr));
builder.Services.AddSingleton<IObjectStorage, R2ObjectStorage>();

// Modules (see docs/standards/01-aspnet-core.md)
builder.Services
    .AddIdentityModule(builder.Configuration)
    .AddNotificationModule()
    .AddMeasurementModule()
    .AddSupportModule()
    .AddTailorsModule()
    .AddPricingModule(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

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

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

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
