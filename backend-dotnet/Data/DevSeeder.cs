using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Api.Models;

namespace TailorFit.Api.Data;

public static class DevSeeder
{
    private const string SeedEnabledKey = "SEED_DEV_DATA";
    private const string SeedPasswordKey = "SEED_DEV_PASSWORD";

    public static async Task SeedAsync(
        TailorFitDbContext db,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger logger)
    {
        if (!bool.TryParse(configuration[SeedEnabledKey], out var enabled) || !enabled)
            return;

        if (!environment.IsDevelopment())
        {
            logger.LogWarning("SEED_DEV_DATA is dev-only; refusing to seed users outside Development.");
            return;
        }

        var password = configuration[SeedPasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("{Key} is not set; skipping dev seed data.", SeedPasswordKey);
            return;
        }

        // Reuse the bootstrap admin identity when configured so dev seeding does not add a second admin.
        var adminEmail = configuration["BOOTSTRAP_ADMIN_EMAIL"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(adminEmail))
            adminEmail = "admin@tailorfit.test";

        var seeds = new[]
        {
            new SeedUser(adminEmail, "Dev Admin", "Admin"),
            new SeedUser("tailor1@tailorfit.test", "Dev Tailor 1", "Tailor"),
            new SeedUser("tailor2@tailorfit.test", "Dev Tailor 2", "Tailor"),
            new SeedUser("tailor3@tailorfit.test", "Dev Tailor 3", "Tailor"),
            new SeedUser("rider1@tailorfit.test", "Dev Rider 1", "Rider"),
            new SeedUser("rider2@tailorfit.test", "Dev Rider 2", "Rider"),
            new SeedUser("customer1@tailorfit.test", "Dev Customer 1", "Customer"),
            new SeedUser("customer2@tailorfit.test", "Dev Customer 2", "Customer")
        };

        var hasher = new PasswordHasher<User>();
        var created = 0;

        foreach (var seed in seeds)
        {
            var email = seed.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(u => u.Email == email))
                continue;

            var user = new User
            {
                Email = email,
                FullName = seed.FullName,
                Role = seed.Role
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
            created++;
        }

        if (created == 0)
        {
            logger.LogInformation("Dev seed users already exist; nothing to add.");
            return;
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Added {Count} dev seed users.", created);
    }

    private sealed record SeedUser(string Email, string FullName, string Role);
}
