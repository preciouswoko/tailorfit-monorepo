using System.Collections.Concurrent;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Stands in for Cloudflare R2 so scan flows run without credentials; records what was deleted.</summary>
public sealed class InMemoryObjectStorage : IObjectStorage
{
    private readonly ConcurrentDictionary<string, byte> _deleted = new();

    public bool IsConfigured => true;

    public IReadOnlyCollection<string> DeletedKeys => _deleted.Keys.ToArray();

    public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) =>
        $"https://storage.integration.test/put/{objectKey}";

    public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) =>
        $"https://storage.integration.test/get/{objectKey}";

    public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
    {
        foreach (var key in objectKeys) _deleted.TryAdd(key, 0);
        return Task.FromResult(objectKeys.Count);
    }
}
