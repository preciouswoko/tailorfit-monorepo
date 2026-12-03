using System.Net;
using System.Text;
using TailorFit.Api.Tests.Integration.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Every protected endpoint is called anonymously and with each role. Anonymous must get 401; a role that is not
/// allowed must get 403; an allowed role must get past authorization (any status other than 401 or 403).
/// When you add an endpoint, add a row to <see cref="Endpoints"/>.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class RoleMatrixTests(TailorFitApiFactory api)
{
    private const string AnyId = "does-not-exist";
    private static readonly string[] AnyRole = TestRoles.All;
    private static readonly string[] AdminOnly = [TestRoles.Admin];

    public static readonly TheoryData<string, string, string, string[]> Endpoints = new()
    {
        // method, path, JSON body, roles allowed
        { "POST", "/api/auth/logout", """{"refreshToken":"unknown"}""", AnyRole },
        { "GET", "/api/users/me", "", AnyRole },
        { "PATCH", "/api/users/me", """{"fullName":"Renamed"}""", AnyRole },
        { "POST", "/api/users/me/consents", """{"purpose":"BodyScanProcessing","policyVersion":"old"}""", AnyRole },
        { "DELETE", "/api/users/me/consents/BodyScanProcessing", "", AnyRole },
        { "POST", "/api/scans", """{"heightCm":175}""", AnyRole },
        { "POST", $"/api/scans/{AnyId}/dispatch", "", AnyRole },
        { "GET", "/api/scans/me", "", AnyRole },
        { "DELETE", "/api/scans/me", "", AnyRole },
        { "GET", $"/api/scans/{AnyId}", "", AnyRole },
        { "POST", "/api/auth/device-token", """{"fcmToken":"t","platform":"android"}""", AnyRole },
        { "GET", "/api/notifications/me", "", AnyRole },
        { "POST", $"/api/notifications/{AnyId}/read", "", AnyRole },
        { "POST", "/api/notifications/broadcast", """{"targetRole":"Tailor","title":"t","body":"b"}""", AdminOnly },
        { "GET", "/api/support/tickets", "", AnyRole },
        { "POST", "/api/support/tickets", """{"subject":"s","description":"d"}""", AnyRole },
        { "POST", $"/api/support/tickets/{AnyId}/resolve", """{"action":"Refund","resolutionNote":"n"}""", AdminOnly },
        { "GET", "/api/admin/stats", "", AdminOnly },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Anonymous_callers_are_rejected(string method, string path, string body, string[] allowed)
    {
        _ = allowed;
        var response = await api.CreateAnonymousClient().SendAsync(Request(method, path, body));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Each_role_is_allowed_or_forbidden_as_declared(string method, string path, string body, string[] allowed)
    {
        foreach (var role in TestRoles.All)
        {
            var user = await api.CreateClientAsync(role);

            var response = await user.Http.SendAsync(Request(method, path, body));

            if (allowed.Contains(role))
                Assert.True(
                    response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden),
                    $"{role} should reach {method} {path} but got {(int)response.StatusCode}");
            else
                Assert.True(
                    response.StatusCode == HttpStatusCode.Forbidden,
                    $"{role} should be forbidden from {method} {path} but got {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task Public_endpoints_need_no_token()
    {
        var client = api.CreateAnonymousClient();

        var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    private static HttpRequestMessage Request(string method, string path, string body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body.Length > 0)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }
}
