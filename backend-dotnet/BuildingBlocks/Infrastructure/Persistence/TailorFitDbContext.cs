using Microsoft.EntityFrameworkCore;

namespace TailorFit.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Shared unit of work for the modular monolith. It knows no module types: each module registers its own
/// entity configurations (IEntityTypeConfiguration) and owns its tables. Modules never touch another module's tables.
/// </summary>
public sealed class TailorFitDbContext : DbContext
{
    public TailorFitDbContext(DbContextOptions<TailorFitDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TailorFitDbContext).Assembly);
}
