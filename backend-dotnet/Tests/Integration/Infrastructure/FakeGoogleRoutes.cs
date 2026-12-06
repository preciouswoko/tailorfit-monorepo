using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Stands in for routes.googleapis.com computeRoutes. Every route is <see cref="DefaultMeters"/> long unless a test
/// sets one for its destination with <see cref="SetRoute"/>, or marks the destination unreachable with
/// <see cref="NoRouteTo"/>. Requests are kept so tests can check that only coordinates leave the server.
/// </summary>
public sealed class FakeGoogleRoutes
{
    public const string ApiKey = "test-google-maps-key";
    public const long DefaultMeters = 12_000;
    public const int DefaultSeconds = 1_800;

    private readonly ConcurrentDictionary<(double, double), (long Meters, int Seconds)?> _routes = new();

    public ConcurrentQueue<string> Bodies { get; } = new();

    public void SetRoute(double toLatitude, double toLongitude, long meters, int seconds = DefaultSeconds) =>
        _routes[(toLatitude, toLongitude)] = (meters, seconds);

    public void NoRouteTo(double toLatitude, double toLongitude) => _routes[(toLatitude, toLongitude)] = null;

    internal HttpResponseMessage Handle(HttpRequestMessage request, string? body)
    {
        if (request.Method != HttpMethod.Post || request.RequestUri!.AbsolutePath != "/directions/v2:computeRoutes")
            return Json(HttpStatusCode.NotFound, new { });
        if (!request.Headers.TryGetValues("X-Goog-Api-Key", out var keys) || keys.Single() != ApiKey)
            return Json(HttpStatusCode.Forbidden, new { error = new { code = 403 } });

        Bodies.Enqueue(body!);
        using var json = JsonDocument.Parse(body!);
        var to = json.RootElement.GetProperty("destination").GetProperty("location").GetProperty("latLng");
        var key = (to.GetProperty("latitude").GetDouble(), to.GetProperty("longitude").GetDouble());

        if (_routes.TryGetValue(key, out var route) && route is null) return Json(HttpStatusCode.OK, new { });
        var (meters, seconds) = route ?? (DefaultMeters, DefaultSeconds);
        return Json(HttpStatusCode.OK, new { routes = new[] { new { distanceMeters = meters, duration = $"{seconds}s" } } });
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}

public sealed class FakeGoogleRoutesHandler(FakeGoogleRoutes routes) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return routes.Handle(request, body);
    }
}
