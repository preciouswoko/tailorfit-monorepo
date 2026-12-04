namespace TailorFit.Modules.Identity.Infrastructure;

public sealed record JwtOptions(string Secret, string Issuer, string Audience)
{
    public const int MinSecretLength = 32;

    public static JwtOptions FromConfiguration(IConfiguration config, bool isDevelopment)
    {
        var secret = config["JWT_SECRET"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < MinSecretLength)
            throw new InvalidOperationException("JWT_SECRET must be configured and at least 32 characters long.");

        PlaceholderSecrets.EnsureJwtSecretIsNotPlaceholder(secret, isDevelopment);

        return new JwtOptions(
            secret,
            config["JWT_ISSUER"] ?? "tailorfit-api",
            config["JWT_AUDIENCE"] ?? "tailorfit-clients");
    }
}
