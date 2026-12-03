using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public sealed class RegisterUser(IUserRepository users, IPasswordHasher hasher, IAccessTokenIssuer tokens)
{
    public const int MinPasswordLength = 8;

    public async Task<Result<AuthResponse>> HandleAsync(RegisterRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || request.Password.Length < MinPasswordLength)
            return Error.Validation("Valid email and password (min 8 chars) required.");

        var role = Roles.MatchSelfRegisterable(request.Role);
        if (role is null)
            return Error.Validation("Role must be Customer, Tailor, or Rider.");

        var email = User.NormalizeEmail(request.Email);
        if (await users.EmailExistsAsync(email, ct))
            return Error.Conflict("An account with that email already exists.");

        var user = User.Create(email, request.FullName, role);
        user.SetPasswordHash(hasher.Hash(user, request.Password));
        await users.AddAsync(user, ct);

        return new AuthResponse(tokens.Issue(user), user.Id, user.Email, user.Role);
    }
}
