using Microsoft.Extensions.Logging.Abstractions;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class DeleteMyScanDataTests
{
    [Fact]
    public async Task Deletes_only_the_callers_scan_rows_and_photos()
    {
        var aliceOne = ScanJob.Start("USR-A", 175, 70);
        var aliceTwo = ScanJob.Start("USR-A", 181, 80);
        var bob = ScanJob.Start("USR-B", 168, 60);
        var repository = new FakeScanRepository(aliceOne, aliceTwo, bob);
        var storage = new FakeObjectStorage();
        var useCase = new DeleteMyScanData(repository, storage, NullLogger<DeleteMyScanData>.Instance);

        var result = await useCase.HandleAsync("USR-A");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.DeletedScans);
        Assert.Equal(4, result.Value.DeletedPhotos);
        Assert.Equal(bob.Id, Assert.Single(repository.Remaining).Id);

        Assert.Equal(
            new[]
            {
                aliceOne.FrontObjectKey, aliceOne.SideObjectKey,
                aliceTwo.FrontObjectKey, aliceTwo.SideObjectKey
            }.OrderBy(key => key),
            storage.DeletedKeys.OrderBy(key => key));
        Assert.DoesNotContain(bob.FrontObjectKey, storage.DeletedKeys);
        Assert.DoesNotContain(bob.SideObjectKey, storage.DeletedKeys);
    }

    [Fact]
    public async Task A_second_call_is_harmless_and_returns_zero_counts()
    {
        var scan = ScanJob.Start("USR-A", 175, 70);
        var repository = new FakeScanRepository(scan);
        var storage = new FakeObjectStorage();
        var useCase = new DeleteMyScanData(repository, storage, NullLogger<DeleteMyScanData>.Instance);

        var first = await useCase.HandleAsync("USR-A");
        var second = await useCase.HandleAsync("USR-A");

        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value!.DeletedScans);
        Assert.Equal(2, first.Value.DeletedPhotos);
        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value!.DeletedScans);
        Assert.Equal(0, second.Value.DeletedPhotos);
        Assert.Empty(repository.Remaining);
    }

    [Fact]
    public async Task Storage_not_configured_returns_unavailable_and_deletes_nothing()
    {
        var scan = ScanJob.Start("USR-A", 175, 70);
        var repository = new FakeScanRepository(scan);
        var storage = new FakeObjectStorage(isConfigured: false);
        var useCase = new DeleteMyScanData(repository, storage, NullLogger<DeleteMyScanData>.Instance);

        var result = await useCase.HandleAsync("USR-A");

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorKind.Unavailable, result.Error!.Kind);
        Assert.Equal(0, storage.DeleteCalls);
        Assert.Single(repository.Remaining);
        Assert.Equal(0, repository.SaveChangesCalls);
    }

    [Fact]
    public async Task A_storage_failure_leaves_the_rows_for_a_retry()
    {
        var scan = ScanJob.Start("USR-A", 175, 70);
        var repository = new FakeScanRepository(scan);
        var storage = new FakeObjectStorage(throwOnDelete: true);
        var useCase = new DeleteMyScanData(repository, storage, NullLogger<DeleteMyScanData>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() => useCase.HandleAsync("USR-A"));

        Assert.Single(repository.Remaining);
        Assert.Equal(0, repository.SaveChangesCalls);
    }

    /// <summary>In-memory repository that mirrors the real ownership filter.</summary>
    private sealed class FakeScanRepository(params ScanJob[] seed) : IScanRepository
    {
        private readonly List<ScanJob> scans = [.. seed];

        public IReadOnlyList<ScanJob> Remaining => scans;
        public int SaveChangesCalls { get; private set; }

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

        public void Add(ScanJob scan) => scans.Add(scan);

        public void RemoveRange(IEnumerable<ScanJob> scansToRemove)
        {
            var ids = scansToRemove.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            scans.RemoveAll(s => ids.Contains(s.Id));
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            SaveChangesCalls++;
            return Task.CompletedTask;
        }

        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
        {
            SaveChangesCalls++;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeObjectStorage(bool isConfigured = true, bool throwOnDelete = false) : IObjectStorage
    {
        public bool IsConfigured { get; } = isConfigured;
        public List<string> DeletedKeys { get; } = [];
        public int DeleteCalls { get; private set; }

        public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) =>
            throw new NotSupportedException();

        public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string objectKey, CancellationToken ct) => throw new NotSupportedException();

        public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
        {
            DeleteCalls++;
            if (throwOnDelete) throw new InvalidOperationException("Object storage is unavailable.");

            DeletedKeys.AddRange(objectKeys);
            return Task.FromResult(objectKeys.Count);
        }
    }
}
