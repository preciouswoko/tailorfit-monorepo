using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class ScanResultsTests
{
    private static readonly BodyMeasurements SampleMeasurements =
        new(101.5, 88.25, 99, 45.5, 62, 39, 78.5);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetScan_maps_a_completed_scan_and_keeps_the_stored_isEstimate(bool isEstimate)
    {
        var scan = CompletedScan("USR-1", isEstimate);
        var useCase = new GetScan(new FakeScanRepository(scan));

        var result = await useCase.HandleAsync("USR-1", scan.Id);

        Assert.True(result.IsSuccess);
        var value = result.Value!;
        Assert.Equal(scan.Id, value.ScanId);
        Assert.Equal(ScanStatus.Completed, value.Status);
        Assert.Equal(isEstimate, value.IsEstimate);
        Assert.Equal("smplx", value.Method);
        Assert.Equal("https://media.tailorfit.test/avatar.glb", value.AvatarGlbUrl);
        Assert.Equal(SampleMeasurements, value.Measurements);
        Assert.Null(value.ErrorMessage);
        Assert.NotNull(value.CompletedAtUtc);
    }

    [Fact]
    public async Task GetScan_returns_not_found_for_a_scan_owned_by_another_user()
    {
        var scan = CompletedScan("USR-1", isEstimate: true);
        var useCase = new GetScan(new FakeScanRepository(scan));

        var result = await useCase.HandleAsync("USR-2", scan.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, result.Error!.Kind);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task ListMyScans_returns_only_the_callers_scans_capped_at_fifty()
    {
        var mine = Enumerable.Range(0, 55)
            .Select(_ => ScanJob.Start("USR-1", 175, null))
            .ToArray();
        var theirs = ScanJob.Start("USR-2", 180, null);
        var useCase = new ListMyScans(new FakeScanRepository([.. mine, theirs]));

        var results = await useCase.HandleAsync("USR-1");

        Assert.Equal(ListMyScans.MaxResults, results.Count);
        Assert.All(results, r => Assert.Contains(r.ScanId, mine.Select(s => s.Id)));
    }

    private static ScanJob CompletedScan(string userId, bool isEstimate)
    {
        var scan = ScanJob.Start(userId, 175, 70);
        scan.MarkProcessing(DateTimeOffset.UtcNow);
        scan.Complete(
            ScanStatus.Completed,
            isEstimate,
            "smplx",
            "https://media.tailorfit.test/avatar.glb",
            System.Text.Json.JsonSerializer.Serialize(SampleMeasurements),
            null);
        return scan;
    }

    /// <summary>In-memory repository that mirrors the real ownership filter so use-case tests are meaningful.</summary>
    private sealed class FakeScanRepository(params ScanJob[] scans) : IScanRepository
    {
        public Task<ScanJob?> FindAsync(string scanId, CancellationToken ct = default) =>
            Task.FromResult(scans.FirstOrDefault(s => s.Id == scanId));

        public Task<ScanJob?> FindOwnedAsync(string scanId, string userId, CancellationToken ct = default) =>
            Task.FromResult(scans.FirstOrDefault(s => s.Id == scanId && s.UserId == userId));

        public Task<IReadOnlyList<ScanJob>> ListOwnedAsync(string userId, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>(scans
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.CreatedAtUtc)
                .Take(limit)
                .ToList());

        public Task<IReadOnlyList<ScanJob>> ListAllOwnedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>(scans
                .Where(s => s.UserId == userId)
                .ToList());

        public Task<IReadOnlyList<ScanJob>> ListEarlierCompletedForSetAsync(
            string userId, string setId, string excludeScanId, string? method, DateTimeOffset since, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>([]);
        public Task<IReadOnlyList<ScanJob>> ListStaleAsync(
            DateTimeOffset processingBefore, DateTimeOffset uploadBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>([]);

        public void Add(ScanJob scan) => throw new NotSupportedException();

        public void RemoveRange(IEnumerable<ScanJob> scansToRemove) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }
}
