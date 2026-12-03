using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public sealed class LoginUser(IUserRepository users, IPasswordHasher hasher, IAccessTokenIssuer tokens)
{
    private const string InvalidCredentials = "Invalid credentials.";

    public async Task<Result<AuthResponse>> HandleAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByEmailAsync(User.NormalizeEmail(request.Email), ct);
        if (user is null || !hasher.Verify(user, request.Password))
            return Error.Unauthorized(InvalidCredentials);

        return new AuthResponse(tokens.Issue(user), user.Id, user.Email, user.Role);
    }
}
