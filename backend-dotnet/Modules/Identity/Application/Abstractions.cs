using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public interface IUserRepository
{
    Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken ct = default);
    Task<User?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task AddAsync(User user, CancellationToken ct = default);
}

public interface IPasswordHasher
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
}

public interface IAccessTokenIssuer
{
    string Issue(User user);
}
