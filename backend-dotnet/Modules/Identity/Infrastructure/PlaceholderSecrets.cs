namespace TailorFit.Modules.Identity.Infrastructure;

/// <summary>
/// The documented example secrets in <c>.env.example</c> are public. Refusing them outside Development turns a
/// copied-but-unedited deployment file into a startup failure instead of an admin compromise.
/// </summary>
public static class PlaceholderSecrets
{
    private static readonly string[] JwtSecrets =
    [
        "change_me_to_a_random_secret_at_least_32_characters_long"
    ];

    private static readonly string[] BootstrapPasswords =
    [
        "ChangeMeAdmin123!"
    ];

    public static bool IsPlaceholderJwtSecret(string secret) =>
        JwtSecrets.Contains(secret, StringComparer.Ordinal);

    public static bool IsPlaceholderBootstrapPassword(string password) =>
        BootstrapPasswords.Contains(password, StringComparer.Ordinal);

    public static void EnsureJwtSecretIsNotPlaceholder(string secret, bool isDevelopment)
    {
        if (!isDevelopment && IsPlaceholderJwtSecret(secret))
            throw new InvalidOperationException(
                "JWT_SECRET is still the example value from .env.example. Generate a random secret of at least " +
                "32 characters before running outside Development.");
    }

    public static void EnsureBootstrapPasswordIsNotPlaceholder(string password, bool isDevelopment)
    {
        if (!isDevelopment && IsPlaceholderBootstrapPassword(password))
            throw new InvalidOperationException(
                "BOOTSTRAP_ADMIN_PASSWORD is still the example value from .env.example. Set a unique password, " +
                "then remove the bootstrap credentials after the first boot, before running outside Development.");
    }
}
