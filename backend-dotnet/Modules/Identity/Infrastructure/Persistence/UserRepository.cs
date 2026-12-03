using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserRepository(TailorFitDbContext db) : IUserRepository, IUserDirectory
{
    private DbSet<User> Users => db.Set<User>();

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default) =>
        Users.AnyAsync(u => u.Email == normalizedEmail, ct);

    public Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) =>
        Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, ct);

    public async Task AddAsync(User user, CancellationToken ct = default)
    {
        Users.Add(user);
        await db.SaveChangesAsync(ct);
    }

    public Task<string?> GetEmailAsync(string userId, CancellationToken ct = default) =>
        Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<string>> GetEmailsByRoleAsync(string role, CancellationToken ct = default)
    {
        var query = Users.AsNoTracking();
        if (!role.Equals("All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(u => u.Role.ToLower() == role.ToLower());

        return await query.Select(u => u.Email).ToListAsync(ct);
    }
}
