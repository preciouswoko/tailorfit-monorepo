using Microsoft.Extensions.Configuration;
using TailorFit.Modules.Identity.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>The example values in .env.example must never reach a non-Development deployment.</summary>
public class PlaceholderSecretTests
{
    private const string ExampleJwtSecret = "change_me_to_a_random_secret_at_least_32_characters_long";
    private const string ExampleAdminPassword = "ChangeMeAdmin123!";

    [Fact]
    public void Example_jwt_secret_is_rejected_outside_development()
    {
        var config = Config(("JWT_SECRET", ExampleJwtSecret));

        var error = Assert.Throws<InvalidOperationException>(
            () => JwtOptions.FromConfiguration(config, isDevelopment: false));

        Assert.Contains("JWT_SECRET", error.Message);
    }

    [Fact]
    public void Example_jwt_secret_is_allowed_in_development()
    {
        var config = Config(("JWT_SECRET", ExampleJwtSecret));

        var options = JwtOptions.FromConfiguration(config, isDevelopment: true);

        Assert.Equal(ExampleJwtSecret, options.Secret);
    }

    [Fact]
    public void Generated_jwt_secret_is_allowed_outside_development()
    {
        var secret = new string('k', JwtOptions.MinSecretLength);
        var config = Config(("JWT_SECRET", secret));

        var options = JwtOptions.FromConfiguration(config, isDevelopment: false);

        Assert.Equal(secret, options.Secret);
    }

    [Fact]
    public void Example_bootstrap_password_is_rejected_outside_development()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => PlaceholderSecrets.EnsureBootstrapPasswordIsNotPlaceholder(
                ExampleAdminPassword,
                isDevelopment: false));

        Assert.Contains("BOOTSTRAP_ADMIN_PASSWORD", error.Message);
    }

    [Fact]
    public void Example_bootstrap_password_is_allowed_in_development()
    {
        PlaceholderSecrets.EnsureBootstrapPasswordIsNotPlaceholder(ExampleAdminPassword, isDevelopment: true);
    }

    [Fact]
    public void Unique_bootstrap_password_is_allowed_outside_development()
    {
        PlaceholderSecrets.EnsureBootstrapPasswordIsNotPlaceholder("A-unique-admin-password-42!", isDevelopment: false);
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value))
            .Build();
}
