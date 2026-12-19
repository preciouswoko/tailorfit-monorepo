using TailorFit.Modules.DesignIdeas.Domain;

namespace TailorFit.Modules.DesignIdeas.Application;

public interface IDesignIdeaRepository
{
    /// <summary>The idea with its options when it belongs to the customer and has not expired, tracked for changes.</summary>
    Task<DesignIdea?> FindOwnedAsync(string ideaId, string customerUserId, CancellationToken ct = default);

    /// <summary>The idea with its options unless it has expired, tracked for changes (for the worker callback).</summary>
    Task<DesignIdea?> FindAsync(string ideaId, CancellationToken ct = default);

    void Add(DesignIdea idea);

    /// <summary>
    /// Marks the idea as used by an order or custom request so the retention sweep keeps it. False when the idea is
    /// already being deleted. Saved at once, outside the caller's unit of work, so a failed order only keeps it longer.
    /// </summary>
    Task<bool> TryMarkUsedAsync(string ideaId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Unused ideas created before <paramref name="createdBefore"/>, oldest first, including ones whose deletion was interrupted.</summary>
    Task<IReadOnlyList<DesignIdea>> ListUnusedAsync(DateTimeOffset createdBefore, int limit, CancellationToken ct = default);

    /// <summary>Hides an unused idea from its customer before its files are deleted. False when an order used it meanwhile.</summary>
    Task<bool> TryExpireAsync(string ideaId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Deletes an expired, unused idea and its options.</summary>
    Task DeleteExpiredAsync(string ideaId, CancellationToken ct = default);

    /// <summary>Saves, or returns false when another request changed the idea first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>A concept image slot and the pre-signed URL the worker uploads it to.</summary>
public sealed record ConceptUpload(int Slot, string UploadUrl);

/// <summary>
/// What the worker gets: a short-lived link to the fabric photo, the garment and answers as prompt phrases, and where
/// to upload each concept image. No customer details are sent.
/// </summary>
public sealed record DesignIdeaWorkRequest(
    string IdeaId, string FabricImageUrl, string Garment, IReadOnlyList<string> Details, IReadOnlyList<ConceptUpload> ConceptUploads);

/// <summary>The Python worker on Modal that analyses fabric photos and draws FLUX.1 [schnell] concept images.</summary>
public interface IDesignIdeaWorker
{
    /// <summary>True when the worker endpoint is set, so fabric photos can be analysed.</summary>
    bool IsConfigured { get; }

    /// <summary>How many concept images to ask for per idea: 0 while the DESIGN_CONCEPTS_ENABLED flag is off.</summary>
    int ConceptsPerIdea { get; }

    /// <summary>Sends the job; returns null when accepted, otherwise the HTTP status (503 when unreachable).</summary>
    Task<int?> DispatchAsync(DesignIdeaWorkRequest request, CancellationToken ct = default);
}

/// <summary>Checks the worker's HMAC signature. Fails closed when the secret is not set.</summary>
public interface IDesignIdeaCallbackVerifier
{
    bool IsConfigured { get; }
    bool Verify(string? timestamp, string? signature, string rawBody);
}

/// <summary>How many days an unused design idea is kept (DESIGN_IDEA_RETENTION_DAYS, default 30, at least 1).</summary>
public sealed record DesignIdeaRetention(int Days);
