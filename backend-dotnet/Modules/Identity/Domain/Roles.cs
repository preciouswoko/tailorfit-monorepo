namespace TailorFit.Modules.Identity.Domain;

public static class Roles
{
    public const string Customer = "Customer";
    public const string Tailor = "Tailor";
    public const string Rider = "Rider";
    public const string Admin = "Admin";

    private static readonly string[] SelfRegisterable = [Customer, Tailor, Rider];

    /// <summary>Returns the canonical role name a user may pick at sign-up, or null. Admin is never self-registerable.</summary>
    public static string? MatchSelfRegisterable(string? requested) =>
        SelfRegisterable.FirstOrDefault(r => r.Equals(requested, StringComparison.OrdinalIgnoreCase));
}
