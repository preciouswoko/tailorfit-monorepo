using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public sealed class RegisterUser(IUserRepository users, IPasswordHasher hasher, SessionIssuer sessions)
{
    public const int MinPasswordLength = 8;

    public async Task<Result<AuthResponse>> HandleAsync(RegisterRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || (request.Password?.Length ?? 0) < MinPasswordLength)
            return Error.Validation("Valid email and password (min 8 chars) required.");

        if (!User.IsValidFullName(request.FullName))
            return Error.Validation($"Full name is required (max {User.MaxFullNameLength} characters).");

        var role = Roles.MatchSelfRegisterable(request.Role);
        if (role is null)
            return Error.Validation("Role must be Customer, Tailor, or Rider.");

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            phone = PhoneNumber.Normalize(request.PhoneNumber);
            if (phone is null) return Error.Validation(Messages.InvalidPhone);
            if (await users.PhoneExistsAsync(phone, ct: ct)) return Error.Conflict(Messages.PhoneTaken);
        }

        var email = User.NormalizeEmail(request.Email);
        if (await users.EmailExistsAsync(email, ct))
            return Error.Conflict("An account with that email already exists.");

        var user = User.Create(email, request.FullName!, role, phone);
        user.SetPasswordHash(hasher.Hash(user, request.Password!));
        await users.AddAsync(user, ct);

        return await sessions.StartAsync(user, ct);
    }
}

internal static class Messages
{
    public const string InvalidPhone = "Phone number must include the country code, for example +2348012345678.";
    public const string PhoneTaken = "An account with that phone number already exists.";
    public const string InvalidCredentials = "Invalid credentials.";
    public const string InvalidSession = "Session expired. Please sign in again.";
    public const string InvalidResetLink = "This reset link is invalid or has expired. Request a new one.";
}
