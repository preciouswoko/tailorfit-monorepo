namespace TailorFit.Modules.Identity.Contracts;

/// <summary>
/// Sign-up. <see cref="PhoneNumber"/> is optional and must be E.164 (for example +2348012345678).
/// <see cref="AcceptedTerms"/> must name the current version of every legal document the role must accept.
/// <see cref="Gender"/> is Male or Female; it is optional so older app versions can still sign people up.
/// </summary>
public record RegisterRequest(
    string Email,
    string Password,
    string FullName,
    string Role,
    string? PhoneNumber = null,
    IReadOnlyList<TermsReference>? AcceptedTerms = null,
    string? Gender = null);

/// <summary>Sign in with an email or a phone number, plus the password.</summary>
public record LoginRequest(string? Email, string Password, string? PhoneNumber = null);

public record RefreshSessionRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);
public record PasswordResetRequest(string Email);
public record PasswordResetConfirmRequest(string Token, string NewPassword);

/// <summary>
/// A signed-in session. <see cref="Token"/> is the short-lived access token (send as Bearer);
/// <see cref="RefreshToken"/> gets a new pair from /api/auth/refresh and can be used once.
/// </summary>
public record AuthResponse(
    string Token,
    string UserId,
    string Email,
    string Role,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc);
