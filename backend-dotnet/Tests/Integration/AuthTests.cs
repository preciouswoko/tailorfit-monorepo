using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class AuthTests(TailorFitApiFactory api)
{
    private const string Password = "Correct-horse-1";

    [Fact]
    public async Task Register_then_login_returns_a_token_for_the_same_user()
    {
        var client = api.CreateAnonymousClient();
        var email = NewEmail();

        var register = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password, "Ada", "Customer", null, await api.TermsForAsync("Customer")));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var registered = (await register.Content.ReadFromJsonAsync<AuthResponse>())!;

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email.ToUpperInvariant(), Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loggedIn = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;

        Assert.Equal(registered.UserId, loggedIn.UserId);
        Assert.Equal("Customer", loggedIn.Role);
        Assert.False(string.IsNullOrWhiteSpace(loggedIn.Token));
    }

    [Fact]
    public async Task Login_with_the_wrong_password_is_unauthorized()
    {
        var client = api.CreateAnonymousClient();
        var email = NewEmail();
        await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password, "Ada", "Customer", null, await api.TermsForAsync("Customer")));

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Wrong-password-1"));

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Registering_the_same_email_twice_is_a_conflict()
    {
        var client = api.CreateAnonymousClient();
        var email = NewEmail();
        await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password, "Ada", "Tailor", null, await api.TermsForAsync("Tailor")));

        var again = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, Password, "Ada", "Tailor", null, await api.TermsForAsync("Tailor")));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Nobody_can_register_themselves_as_admin()
    {
        var client = api.CreateAnonymousClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(NewEmail(), Password, "Mallory", "Admin"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string NewEmail() => $"auth-{Guid.NewGuid():N}@integration.test";
}
