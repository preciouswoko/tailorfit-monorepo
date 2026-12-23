using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T41: reads every endpoint the running API maps and fails when one is anonymous without being on the public list in
/// AGENTS.md, or when a protected endpoint has no row in <see cref="RoleMatrixTests.Endpoints"/>. A new endpoint
/// therefore can't ship without its auth rule being written down and tested.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class EndpointCoverageTests(TailorFitApiFactory api)
{
    /// <summary>The only endpoints that may be called without a token (AGENTS.md, "Core Security & Engineering Rules").</summary>
    private static readonly HashSet<string> PublicEndpoints = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET /health",
        "POST /api/auth/register",
        "POST /api/auth/login",
        "POST /api/auth/login/verify",
        "POST /api/auth/refresh",
        "POST /api/auth/password-reset/request",
        "POST /api/auth/password-reset/confirm",
        "POST /api/scans/{scanId}/complete",
        "POST /api/design-ideas/{ideaId}/complete",
        "POST /api/payments/paystack/webhook",
        "GET /api/legal/documents/current",
        "GET /api/content/onboarding",
        "POST /api/client-errors",
        "GET /api/shared-wishlists/{shareToken}",
        "POST /api/shared-wishlists/{shareToken}/items/{designId}/payments",
        "GET /api/shared-wishlists/{shareToken}/payments/{paymentReference}",
    };

    [Fact]
    public void Only_the_documented_public_endpoints_allow_anonymous_callers()
    {
        var anonymous = MappedEndpoints().Where(e => !e.RequiresAuth).Select(e => e.Key).ToList();

        var unexpected = anonymous.Where(key => !PublicEndpoints.Contains(key)).ToList();

        Assert.True(unexpected.Count == 0, $"Anonymous endpoints not on the public list: {string.Join(", ", unexpected)}");
    }

    [Fact]
    public void Every_protected_endpoint_has_a_role_matrix_row()
    {
        var rows = RoleMatrixTests.Endpoints
            .Select(row => ((string)row[0], ((string)row[1]).Split('?')[0]))
            .ToList();

        var protectedEndpoints = MappedEndpoints().Where(e => e.RequiresAuth && !e.IsHub).ToList();
        Assert.True(protectedEndpoints.Count > 100, $"Only {protectedEndpoints.Count} protected endpoints were found; the endpoint scan is broken.");

        var missing = protectedEndpoints
            .Where(e => !rows.Any(row => string.Equals(row.Item1, e.Method, StringComparison.OrdinalIgnoreCase) && Matches(e.Pattern, row.Item2)))
            .Select(e => e.Key)
            .ToList();

        Assert.True(missing.Count == 0, $"Protected endpoints with no RoleMatrixTests row: {string.Join(", ", missing)}");
    }

    private sealed record Mapped(string Method, RoutePattern Pattern, bool RequiresAuth, bool IsHub)
    {
        public string Key => $"{Method} /{string.Join('/', Pattern.PathSegments.Select(Text))}";
    }

    private IEnumerable<Mapped> MappedEndpoints()
    {
        var sources = api.Services.GetServices<EndpointDataSource>();
        foreach (var endpoint in sources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>())
        {
            var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"];
            var allowsAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var requiresAuth = !allowsAnonymous && endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0;
            var isHub = endpoint.RoutePattern.RawText?.StartsWith("/hubs", StringComparison.OrdinalIgnoreCase) == true;
            foreach (var method in methods)
                yield return new Mapped(method, endpoint.RoutePattern, requiresAuth, isHub);
        }
    }

    private static bool Matches(RoutePattern pattern, string path)
    {
        var parts = path.Trim('/').Split('/');
        if (parts.Length != pattern.PathSegments.Count) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            var segment = pattern.PathSegments[i];
            if (segment.IsSimple && segment.Parts[0] is RoutePatternParameterPart) continue;
            if (!string.Equals(Text(segment), parts[i], StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static string Text(RoutePatternPathSegment segment) => string.Concat(segment.Parts.Select(part => part switch
    {
        RoutePatternLiteralPart literal => literal.Content,
        RoutePatternParameterPart parameter => $"{{{parameter.Name}}}",
        RoutePatternSeparatorPart separator => separator.Content,
        _ => string.Empty
    }));
}
