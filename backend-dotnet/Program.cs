using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TailorFit.Api.Data;
using TailorFit.Api.Hubs;
using TailorFit.Api.Models;
using TailorFit.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var jwtSecret = builder.Configuration["JWT_SECRET"];
if (string.IsNullOrWhiteSpace(jwtSecret) || jwtSecret.Length < 32)
    throw new InvalidOperationException("JWT_SECRET must be configured and at least 32 characters long.");

var connStr = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required.");

builder.Services.AddDbContext<TailorFitDbContext>(opt => opt.UseNpgsql(connStr));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["JWT_ISSUER"] ?? "tailorfit-api",
            ValidAudience = builder.Configuration["JWT_AUDIENCE"] ?? "tailorfit-clients",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
        opt.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                var accessToken = ctx.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs/tailorfit"))
                    ctx.Token = accessToken;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<IR2StorageService, R2StorageService>();
builder.Services.AddSingleton<INotificationService, NotificationService>();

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

// Apply PostgreSQL migrations and optionally seed bootstrap admin/dev data
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
    db.Database.Migrate();

    var adminEmail = builder.Configuration["BOOTSTRAP_ADMIN_EMAIL"];
    var adminPass = builder.Configuration["BOOTSTRAP_ADMIN_PASSWORD"];
    if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPass))
    {
        var norm = adminEmail.Trim().ToLowerInvariant();
        if (!db.Users.Any(u => u.Email == norm))
        {
            var admin = new User { Email = norm, FullName = "TailorFit Admin", Role = "Admin" };
            admin.PasswordHash = new PasswordHasher<User>().HashPassword(admin, adminPass);
            db.Users.Add(admin);
            db.SaveChanges();
        }
    }

    await DevSeeder.SeedAsync(db, builder.Configuration, app.Environment, app.Logger);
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
app.MapHub<TailorFitHub>("/hubs/tailorfit");

app.Run();
