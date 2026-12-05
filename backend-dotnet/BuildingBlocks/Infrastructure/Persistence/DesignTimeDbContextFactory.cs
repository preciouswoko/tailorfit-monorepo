using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TailorFit.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef</c> build the model without starting the API or connecting to a database. The connection
/// string is never used to add a migration; the real one comes from configuration at runtime.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<TailorFitDbContext>
{
    public TailorFitDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TailorFitDbContext>()
            .UseNpgsql("Host=localhost;Database=tailorfit;Username=tailorfit;Password=design-time-only")
            .Options);
}
