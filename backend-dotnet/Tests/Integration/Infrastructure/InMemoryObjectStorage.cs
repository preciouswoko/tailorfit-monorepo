using System.Collections.Concurrent;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Stands in for Cloudflare R2 so scan flows run without credentials; records what was deleted.</summary>
public sealed class InMemoryObjectStorage : IObjectStorage
{
    private const string PutPrefix = "https://storage.integration.test/put/";

    private readonly ConcurrentDictionary<string, byte> _deleted = new();
    private readonly ConcurrentDictionary<string, byte> _uploaded = new();

    public bool IsConfigured => true;

    public IReadOnlyCollection<string> DeletedKeys => _deleted.Keys.ToArray();

    public string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15) =>
        $"{PutPrefix}{objectKey}";

    /// <summary>Acts as the client finishing the upload to a pre-signed PUT URL.</summary>
    public void CompleteUpload(string uploadUrl)
    {
        if (!uploadUrl.StartsWith(PutPrefix, StringComparison.Ordinal))
            throw new ArgumentException("Not an upload URL from this storage.", nameof(uploadUrl));
        _uploaded.TryAdd(uploadUrl[PutPrefix.Length..], 0);
    }

    public Task<bool> ExistsAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(_uploaded.ContainsKey(objectKey) && !_deleted.ContainsKey(objectKey));

    public string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15) =>
        $"https://storage.integration.test/get/{objectKey}";

    /// <summary>Deletes of keys that start with this fail until it is set back to null, as in a storage outage.</summary>
    public string? FailDeletesUnder { get; set; }

    public Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct)
    {
        if (FailDeletesUnder is { } prefix && objectKeys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal)))
            throw new IOException("Storage is down.");
        foreach (var key in objectKeys) _deleted.TryAdd(key, 0);
        return Task.FromResult(objectKeys.Count);
    }
}
