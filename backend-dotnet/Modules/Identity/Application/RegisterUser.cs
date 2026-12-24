using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public sealed class RegisterUser(
    IUserRepository users,
    IPasswordHasher hasher,
    SessionIssuer sessions,
    CurrentLegalDocuments legalDocuments,
    ITermsAcceptanceRepository acceptances,
    AccountActivity activity,
    IBlacklist blacklist,
    TimeProvider clock)
{
    public const int MinPasswordLength = 8;

    public async Task<Result<AuthResponse>> HandleAsync(RegisterRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || (request.Password?.Length ?? 0) < MinPasswordLength)
            return Error.Validation("Valid email and password (min 8 chars) required.");

        if (!User.IsValidFullName(request.FullName))
            return Error.Validation($"Full name is required (max {User.MaxFullNameLength} characters).");

        var role = Roles.MatchSelfRegisterable(request.Role);
        if (role is null)
            return Error.Validation("Role must be Customer, Tailor, or Rider.");

        if (!Genders.TryParse(request.Gender, out var gender)) return Error.Validation(Genders.InvalidMessage);

        var required = await legalDocuments.ForRoleAsync(role, ct);
        var (accepted, termsError) = TermsMatching.Match(required, request.AcceptedTerms);
        if (termsError is not null) return Error.Validation(termsError);
        var missing = required.Except(accepted).ToList();
        if (missing.Count > 0) return Error.Validation(TermsMatching.MissingMessage(missing));

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            phone = PhoneNumber.Normalize(request.PhoneNumber);
            if (phone is null) return Error.Validation(Messages.InvalidPhone);
            if (await users.PhoneExistsAsync(phone, ct: ct)) return Error.Conflict(Messages.PhoneTaken);
        }

        var email = User.NormalizeEmail(request.Email);
        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(email, phone, origin.DeviceId), ct))
            return Error.Forbidden(Messages.Blacklisted);
        if (await users.EmailExistsAsync(email, ct))
            return Error.Conflict("An account with that email already exists.");

        var user = User.Create(email, request.FullName!, role, phone, gender);
        user.SetPasswordHash(hasher.Hash(user, request.Password!));

        // Saved together with the user, so no account ever exists without its acceptances.
        var now = clock.GetUtcNow();
        foreach (var document in accepted)
            acceptances.Add(TermsAcceptance.Record(user.Id, document, origin, now));
        activity.TrackSignUp(user, origin);
        await users.AddAsync(user, ct);

        return await sessions.StartAsync(user, DeviceKeys.For(origin), ct);
    }
}

internal static class Messages
{
    public const string InvalidPhone = "Phone number must include the country code, for example +2348012345678.";
    public const string PhoneTaken = "An account with that phone number already exists.";
    public const string InvalidCredentials = "Invalid credentials.";
    public const string InvalidSession = "Session expired. Please sign in again.";
    public const string Blacklisted = "This account can't be used. Contact support.";
    public const string Deactivated = "This account has been deactivated. Contact a TailorFit Super Admin.";
    public const string CodeNotSent = "We couldn't email your sign-in code. Please try again in a few minutes.";
    public const string InvalidResetLink = "This reset link is invalid or has expired. Request a new one.";

    public static string TooManyWrongPasswords(TimeSpan wait)
    {
        var minutes = (int)Math.Ceiling(wait.TotalMinutes);
        return $"Too many wrong passwords. Wait {minutes} {(minutes == 1 ? "minute" : "minutes")} and try again, or reset your password.";
    }
}
