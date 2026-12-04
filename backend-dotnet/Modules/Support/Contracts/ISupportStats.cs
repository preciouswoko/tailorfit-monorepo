namespace TailorFit.Modules.Support.Contracts;

/// <summary>Read-only ticket counts other modules may compose into dashboards.</summary>
public interface ISupportStats
{
    Task<int> CountOpenAsync(CancellationToken ct = default);
}
