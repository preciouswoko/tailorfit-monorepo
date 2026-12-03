using Xunit;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Every integration test class joins this collection so they share one Postgres container and one API host.
/// Tests isolate themselves by creating their own users, so no table reset is needed between tests.
/// </summary>
[CollectionDefinition(Name)]
public sealed class IntegrationCollection : ICollectionFixture<TailorFitApiFactory>
{
    public const string Name = "Integration";
}
