using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Seeding;

/// <summary>Creates the bootstrap admin and, in Development only, the dev test users.</summary>
internal sealed class IdentitySeeder(
    TailorFitDbContext db,
    IPasswordHasher hasher,
    IConfiguration config,
    IHostEnvironment environment,
    ILogger<IdentitySeeder> logger)
{
    private const string SeedEnabledKey = "SEED_DEV_DATA";
    private const string SeedPasswordKey = "SEED_DEV_PASSWORD";

    private static readonly SeedUser[] DevUsers =
    [
        new("tailor1@tailorfit.test", "Dev Tailor 1", Roles.Tailor),
        new("tailor2@tailorfit.test", "Dev Tailor 2", Roles.Tailor),
        new("tailor3@tailorfit.test", "Dev Tailor 3", Roles.Tailor),
        new("rider1@tailorfit.test", "Dev Rider 1", Roles.Rider),
        new("rider2@tailorfit.test", "Dev Rider 2", Roles.Rider),
        new("customer1@tailorfit.test", "Dev Customer 1", Roles.Customer),
        new("customer2@tailorfit.test", "Dev Customer 2", Roles.Customer)
    ];

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await SeedBootstrapAdminAsync(ct);
        await SeedDevUsersAsync(ct);
    }

    private async Task SeedBootstrapAdminAsync(CancellationToken ct)
    {
        var email = config["BOOTSTRAP_ADMIN_EMAIL"];
        var password = config["BOOTSTRAP_ADMIN_PASSWORD"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        PlaceholderSecrets.EnsureBootstrapPasswordIsNotPlaceholder(password, environment.IsDevelopment());

        if (await AddIfMissingAsync(new SeedUser(email, "TailorFit Admin", Roles.Admin), password, ct))
            await db.SaveChangesAsync(ct);
    }

    private async Task SeedDevUsersAsync(CancellationToken ct)
    {
        if (!bool.TryParse(config[SeedEnabledKey], out var enabled) || !enabled)
            return;

        if (!environment.IsDevelopment())
        {
            logger.LogWarning("SEED_DEV_DATA is dev-only; refusing to seed users outside Development.");
            return;
        }

        var password = config[SeedPasswordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("{Key} is not set; skipping dev seed data.", SeedPasswordKey);
            return;
        }

        // Reuse the bootstrap admin when configured so dev seeding does not add a second admin.
        var adminEmail = config["BOOTSTRAP_ADMIN_EMAIL"];
        var admin = new SeedUser(string.IsNullOrWhiteSpace(adminEmail) ? "admin@tailorfit.test" : adminEmail, "Dev Admin", Roles.Admin);

        var created = 0;
        foreach (var seed in DevUsers.Prepend(admin))
        {
            if (await AddIfMissingAsync(seed, password, ct))
                created++;
        }

        if (created == 0)
        {
            logger.LogInformation("Dev seed users already exist; nothing to add.");
            return;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Added {Count} dev seed users.", created);
    }

    private async Task<bool> AddIfMissingAsync(SeedUser seed, string password, CancellationToken ct)
    {
        var email = User.NormalizeEmail(seed.Email);
        if (await db.Set<User>().AnyAsync(u => u.Email == email, ct))
            return false;

        var user = User.Create(email, seed.FullName, seed.Role);
        user.SetPasswordHash(hasher.Hash(user, password));
        if (seed.Role == Roles.Admin)
            user.SetAdminPermissions(TailorFit.BuildingBlocks.Application.AdminPermissions.SuperAdmin);
        db.Set<User>().Add(user);
        return true;
    }

    private sealed record SeedUser(string Email, string FullName, string Role);
}
