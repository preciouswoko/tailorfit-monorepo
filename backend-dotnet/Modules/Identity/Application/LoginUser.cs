using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>Signs in by email or by phone number. Unknown accounts and wrong passwords look the same (401).</summary>
public sealed class LoginUser(IUserRepository users, IPasswordHasher hasher, SessionIssuer sessions)
{
    public async Task<Result<AuthResponse>> HandleAsync(LoginRequest request, CancellationToken ct = default)
    {
        var user = await FindAsync(request, ct);
        if (user is null || string.IsNullOrEmpty(request.Password) || !hasher.Verify(user, request.Password))
            return Error.Unauthorized(Messages.InvalidCredentials);

        return await sessions.StartAsync(user, ct);
    }

    private Task<User?> FindAsync(LoginRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Email))
            return users.FindByEmailAsync(User.NormalizeEmail(request.Email), ct);

        var phone = PhoneNumber.Normalize(request.PhoneNumber);
        return phone is null ? Task.FromResult<User?>(null) : users.FindByPhoneAsync(phone, ct);
    }
}
