using System.Collections.Concurrent;
using TailorFit.Modules.DesignIdeas.Application;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Stands in for the Modal design ideas worker. Off by default (as when MODAL_DESIGN_IDEAS_ENDPOINT is unset); a test
/// switches it on, sets how many concepts are asked for, and reads what was sent. Tests in the collection run one at a
/// time, so a test that changes it resets it with <see cref="Reset"/>.
/// </summary>
public sealed class FakeDesignIdeaWorker : IDesignIdeaWorker
{
    private readonly ConcurrentQueue<DesignIdeaWorkRequest> _requests = new();

    public bool IsConfigured { get; set; }
    public int ConceptsPerIdea { get; set; }

    /// <summary>When set, dispatch answers with this HTTP status instead of accepting.</summary>
    public int? FailWith { get; set; }

    public IReadOnlyCollection<DesignIdeaWorkRequest> Requests => _requests.ToArray();

    public Task<int?> DispatchAsync(DesignIdeaWorkRequest request, CancellationToken ct = default)
    {
        _requests.Enqueue(request);
        return Task.FromResult(FailWith);
    }

    public void Reset()
    {
        IsConfigured = false;
        ConceptsPerIdea = 0;
        FailWith = null;
    }
}
