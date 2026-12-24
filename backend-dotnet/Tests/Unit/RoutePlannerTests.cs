using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Maps;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Which maps provider is used, and that a missing route is never replaced by a guess.</summary>
public class RoutePlannerTests
{
    private const string Found = """{"code":"Ok","routes":[{"distance":8420.6,"duration":1145.2}]}""";
    private static readonly GeoCoordinate Ikeja = new(6.6018, 3.3515);
    private static readonly GeoCoordinate VictoriaIsland = new(6.4281, 3.4219);

    [Fact]
    public async Task Without_a_provider_nothing_is_sent_and_there_is_no_route()
    {
        var server = new StubServer(HttpStatusCode.OK, Found);
        var planner = Planner(server);

        Assert.False(planner.IsConfigured);
        Assert.Null(await planner.DriveAsync(Ikeja, VictoriaIsland));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task The_named_osrm_server_gives_the_road_distance()
    {
        var server = new StubServer(HttpStatusCode.OK, Found);
        var planner = Planner(server, ("OSRM_BASE_URL", "https://osrm.example/"));

        Assert.True(planner.IsConfigured);
        Assert.Equal(new RouteEstimate(8421, 1146), await planner.DriveAsync(Ikeja, VictoriaIsland));
        Assert.Equal(
            "https://osrm.example/route/v1/driving/3.351500,6.601800;3.421900,6.428100?overview=false",
            Assert.Single(server.Requests));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, """{"code":"NoRoute","routes":[]}""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task A_failed_osrm_answer_is_no_route_rather_than_an_estimate(HttpStatusCode status, string body)
    {
        var planner = Planner(new StubServer(status, body), ("OSRM_BASE_URL", "https://osrm.example"));

        Assert.Null(await planner.DriveAsync(Ikeja, VictoriaIsland));
    }

    [Fact]
    public void Google_is_used_when_it_has_a_key()
    {
        var planner = Planner(
            new StubServer(HttpStatusCode.OK, Found), ("GOOGLE_MAPS_API_KEY", "key"), ("OSRM_BASE_URL", "https://osrm.example"));

        Assert.IsType<GoogleRoutePlanner>(planner);
    }

    private static IRoutePlanner Planner(StubServer server, params (string Key, string Value)[] settings)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value))
            .Build();
        var services = new ServiceCollection().AddLogging().AddSingleton<IConfiguration>(config).AddRoutePlanner();
        services.AddHttpClient(OsrmRoutePlanner.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => server);
        return services.BuildServiceProvider().GetRequiredService<IRoutePlanner>();
    }

    private sealed class StubServer(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
