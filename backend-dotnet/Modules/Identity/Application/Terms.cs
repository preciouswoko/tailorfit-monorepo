using Microsoft.Extensions.Caching.Memory;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public interface ILegalDocumentRepository
{
    /// <summary>The newest version of each kind.</summary>
    Task<IReadOnlyList<LegalDocument>> ListCurrentAsync(CancellationToken ct = default);

    Task<LegalDocument?> FindAsync(string documentId, CancellationToken ct = default);
    Task<bool> AnyOfKindAsync(string kind, CancellationToken ct = default);
    Task<PagedResponse<LegalDocument>> ListAsync(string? kind, PageRequest page, CancellationToken ct = default);
    void Add(LegalDocument document);

    /// <summary>Saves, or returns false when the kind and version already exist.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface ITermsAcceptanceRepository
{
    Task<IReadOnlyList<TermsAcceptance>> ListForUserAsync(string userId, CancellationToken ct = default);

    Task<PagedResponse<TermsAcceptanceRecordResponse>> ListForDocumentAsync(
        string documentId, PageRequest page, CancellationToken ct = default);

    void Add(TermsAcceptance acceptance);

    /// <summary>Saves, or returns false when a racing request already recorded the same acceptance.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>
/// The current version of each legal document, cached briefly because the terms gate reads it on every request.
/// Publishing clears the cache on this instance; other instances catch up within <see cref="CacheFor"/>.
/// </summary>
public sealed class CurrentLegalDocuments(ILegalDocumentRepository documents, IMemoryCache cache)
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);
    private const string CacheKey = "legal:current";

    public async Task<IReadOnlyList<LegalDocument>> GetAsync(CancellationToken ct = default) =>
        (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            return await documents.ListCurrentAsync(ct);
        }))!;

    public async Task<IReadOnlyList<LegalDocument>> ForRoleAsync(string role, CancellationToken ct = default)
    {
        var required = LegalDocumentKinds.RequiredFor(role);
        if (required.Count == 0) return [];

        var current = await GetAsync(ct);
        return current.Where(d => required.Contains(d.Kind)).OrderBy(d => IndexOf(d.Kind)).ToList();
    }

    public void Invalidate() => cache.Remove(CacheKey);

    private static int IndexOf(string kind) => LegalDocumentKinds.All.ToList().IndexOf(kind);
}

/// <summary>Which current documents a user still has to accept. Remembers a user who is up to date for a few minutes.</summary>
public sealed class TermsGate(CurrentLegalDocuments current, ITermsAcceptanceRepository acceptances, IMemoryCache cache)
{
    private static readonly TimeSpan RememberUpToDate = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<LegalDocument>> PendingAsync(string userId, string role, CancellationToken ct = default)
    {
        var required = await current.ForRoleAsync(role, ct);
        if (required.Count == 0) return [];

        var ids = required.Select(d => d.Id).ToList();
        var key = $"legal:ok:{userId}:{string.Join(',', ids)}";
        if (cache.TryGetValue(key, out _)) return [];

        var accepted = (await acceptances.ListForUserAsync(userId, ct)).Select(a => a.DocumentId).ToHashSet();
        var pending = required.Where(d => !accepted.Contains(d.Id)).ToList();
        if (pending.Count == 0)
            cache.Set(key, true, RememberUpToDate);
        return pending;
    }
}

/// <summary>Matches what the user says they accepted against the current documents for their role.</summary>
internal static class TermsMatching
{
    public static (IReadOnlyList<LegalDocument> Documents, string? Error) Match(
        IReadOnlyList<LegalDocument> requiredForRole, IReadOnlyList<TermsReference>? accepted)
    {
        var matched = new List<LegalDocument>();
        foreach (var reference in accepted ?? [])
        {
            var document = requiredForRole.FirstOrDefault(d =>
                string.Equals(d.Kind, reference.Kind, StringComparison.OrdinalIgnoreCase));
            if (document is null)
                return ([], $"{reference.Kind} is not a document your role accepts.");
            if (!string.Equals(document.Version, reference.Version, StringComparison.Ordinal))
                return ([], $"{document.Kind} version {reference.Version} is not current; show the user version {document.Version}.");
            if (!matched.Contains(document))
                matched.Add(document);
        }

        return (matched, null);
    }

    public static string MissingMessage(IEnumerable<LegalDocument> missing) =>
        "Accept the current " + string.Join(", ", missing.Select(d => $"{d.Kind} ({d.Version})")) + " to continue.";
}

public sealed class GetCurrentLegalDocuments(CurrentLegalDocuments current)
{
    public async Task<Result<IReadOnlyList<LegalDocumentResponse>>> HandleAsync(string? role, CancellationToken ct = default)
    {
        IReadOnlyList<LegalDocument> documents;
        if (string.IsNullOrWhiteSpace(role))
        {
            documents = await current.GetAsync(ct);
        }
        else
        {
            var matched = Roles.MatchSelfRegisterable(role);
            if (matched is null) return Error.Validation("Role must be Customer, Tailor, or Rider.");
            documents = await current.ForRoleAsync(matched, ct);
        }

        return documents.Select(TermsMapping.ToResponse).ToList();
    }
}

public sealed class GetMyTermsStatus(TermsGate gate, ITermsAcceptanceRepository acceptances)
{
    public async Task<MyTermsStatusResponse> HandleAsync(string userId, string role, CancellationToken ct = default)
    {
        var pending = await gate.PendingAsync(userId, role, ct);
        var accepted = await acceptances.ListForUserAsync(userId, ct);
        return new MyTermsStatusResponse(
            pending.Count == 0,
            pending.Select(TermsMapping.ToResponse).ToList(),
            accepted.OrderByDescending(a => a.AcceptedAtUtc)
                .Select(a => new AcceptedTermsResponse(a.Kind, a.Version, a.AcceptedAtUtc))
                .ToList());
    }
}

/// <summary>Records acceptance of current document versions for the caller's role. Accepting again is harmless.</summary>
public sealed class AcceptTerms(
    CurrentLegalDocuments current,
    ITermsAcceptanceRepository acceptances,
    GetMyTermsStatus status,
    TimeProvider clock)
{
    public async Task<Result<MyTermsStatusResponse>> HandleAsync(
        string userId, string role, AcceptTermsRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        if (request.Accepted is not { Count: > 0 })
            return Error.Validation("Name at least one document to accept.");

        var (documents, error) = TermsMatching.Match(await current.ForRoleAsync(role, ct), request.Accepted);
        if (error is not null) return Error.Validation(error);

        var already = (await acceptances.ListForUserAsync(userId, ct)).Select(a => a.DocumentId).ToHashSet();
        var now = clock.GetUtcNow();
        var added = false;
        foreach (var document in documents.Where(d => !already.Contains(d.Id)))
        {
            acceptances.Add(TermsAcceptance.Record(userId, document, origin, now));
            added = true;
        }

        // A racing request may have recorded the same acceptance first; either way it is recorded.
        if (added) await acceptances.TrySaveChangesAsync(ct);

        return await status.HandleAsync(userId, role, ct);
    }
}

/// <summary>Publishes a new version. From then on the gate asks every user whose role needs it to accept it.</summary>
public sealed class PublishLegalDocument(
    ILegalDocumentRepository documents, CurrentLegalDocuments current, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<LegalDocumentResponse>> HandleAsync(
        string adminUserId, PublishLegalDocumentRequest request, CancellationToken ct = default)
    {
        var (document, error) = LegalDocument.Publish(
            request.Kind, request.Version, request.Title, request.Body, request.ChangeSummary, adminUserId, clock.GetUtcNow());
        if (document is null) return Error.Validation(error);

        documents.Add(document);
        if (!await documents.TrySaveChangesAsync(ct))
            return Error.Conflict($"{document.Kind} version {document.Version} already exists. Use a new version.");

        current.Invalidate();
        await audit.RecordAsync(
            adminUserId,
            AuditActions.LegalDocumentPublished,
            AuditSubjectTypes.LegalDocument,
            document.Id,
            $"{document.Kind} {document.Version}",
            ct);
        return TermsMapping.ToResponse(document);
    }
}

public sealed class ListLegalDocuments(ILegalDocumentRepository documents)
{
    public async Task<Result<PagedResponse<LegalDocumentResponse>>> HandleAsync(
        string? kind, PageRequest page, CancellationToken ct = default)
    {
        string? matched = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            matched = LegalDocumentKinds.Match(kind);
            if (matched is null) return Error.Validation($"Kind must be one of {string.Join(", ", LegalDocumentKinds.All)}.");
        }

        var result = await documents.ListAsync(matched, page, ct);
        return new PagedResponse<LegalDocumentResponse>(
            result.Items.Select(TermsMapping.ToResponse).ToList(), result.Page, result.PageSize, result.Total);
    }
}

public sealed class ListTermsAcceptances(ILegalDocumentRepository documents, ITermsAcceptanceRepository acceptances)
{
    public async Task<Result<PagedResponse<TermsAcceptanceRecordResponse>>> HandleAsync(
        string documentId, PageRequest page, CancellationToken ct = default)
    {
        if (await documents.FindAsync(documentId, ct) is null) return Error.NotFound();
        return await acceptances.ListForDocumentAsync(documentId, page, ct);
    }
}

/// <summary>
/// Seeds clearly marked placeholder documents so sign-up works before the real text exists. Publishing real text
/// through the admin API makes it the current version, and every user is asked to accept it.
/// </summary>
public sealed class LegalDocumentSeeder(ILegalDocumentRepository documents, TimeProvider clock)
{
    public const string SystemUserId = "system";
    public const string PlaceholderVersion = "placeholder-2026-12-04";

    private static readonly Dictionary<string, string> Titles = new()
    {
        [LegalDocumentKinds.TermsOfUse] = "TailorFit Terms of Use",
        [LegalDocumentKinds.PrivacyPolicy] = "TailorFit Privacy Policy",
        [LegalDocumentKinds.TailorAgreement] = "TailorFit Tailor Agreement",
        [LegalDocumentKinds.RiderAgreement] = "TailorFit Rider Agreement",
        [LegalDocumentKinds.FabricLiability] = FabricLiabilityText.Title
    };

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var added = false;
        foreach (var kind in LegalDocumentKinds.All)
        {
            if (await documents.AnyOfKindAsync(kind, ct)) continue;

            var title = Titles[kind];
            var (document, _) = kind == LegalDocumentKinds.FabricLiability
                ? LegalDocument.Publish(kind, FabricLiabilityText.Version, title, FabricLiabilityText.Body, null, SystemUserId, clock.GetUtcNow())
                : LegalDocument.Publish(
                    kind, PlaceholderVersion, title, PlaceholderBody(title), null, SystemUserId, clock.GetUtcNow(), isPlaceholder: true);
            documents.Add(document!);
            added = true;
        }

        // Two instances starting together may both seed; the unique index keeps one set.
        if (added) await documents.TrySaveChangesAsync(ct);
    }

    private static string PlaceholderBody(string title) =>
        $"""
        # {title}

        **Placeholder.** This is not legal text. TailorFit will publish the final version before launch, and you
        will be asked to read and accept it then.

        By continuing you agree to use TailorFit honestly and lawfully, and you understand that TailorFit processes
        your account details as described in the Privacy Policy and docs/NDPA_DATA_POLICY.md.
        """;
}

internal sealed class FabricLiabilityAgreements(ITermsAcceptanceRepository acceptances) : IFabricLiabilityAgreements
{
    public async Task<AgreementAcceptance?> LatestAcceptanceAsync(string userId, CancellationToken ct = default) =>
        (await acceptances.ListForUserAsync(userId, ct))
            .Where(a => a.Kind == LegalDocumentKinds.FabricLiability)
            .OrderByDescending(a => a.AcceptedAtUtc)
            .Select(a => new AgreementAcceptance(a.Version, a.AcceptedAtUtc))
            .FirstOrDefault();
}

/// <summary>
/// The first version of the fabric agreement tailors and riders accept ("I accept"). Seeded as real text, not a
/// placeholder; a reviewed version is published through the admin API and everyone is asked to accept it again.
/// </summary>
internal static class FabricLiabilityText
{
    public const string Title = "Fabric Care and Liability Agreement";
    public const string Version = "2026-12-10";

    public const string Body =
        """
        # Fabric Care and Liability Agreement

        Customers trust TailorFit with their own fabric. While the fabric is with you, you are responsible for it.

        1. **While you hold it.** You hold a customer's fabric from the moment you confirm you received it (a rider
           when they collect it with the handover PIN, a tailor when it is handed to them) until it is handed on with
           the next PIN, or until the finished garment reaches the customer.
        2. **You pay if it is your fault.** If the fabric or the garment made from it is damaged, lost, stolen,
           swapped or spoiled while you hold it through your fault or negligence, you pay TailorFit the cost of
           replacing it, so the customer can be compensated.
        3. **How it is decided.** TailorFit decides who is at fault from the order's dispute, the handover records
           (who confirmed each handover and when, with any photos), messages and any other evidence. You will be told
           the decision and the reason, and you can reply through support.
        4. **How you pay.** TailorFit sends you an invoice for the amount, by email and in the app. Pay it by bank
           transfer by the due date on the invoice, quoting the invoice number.
        5. **What is not your fault.** You do not pay for damage that was there before you received the fabric and
           that you reported at the handover, or for loss caused by events outside your control that you could not
           reasonably have prevented, such as armed robbery reported to the police.

        By ticking "I accept" you agree to this agreement for every order you take on TailorFit.
        """;
}

internal static class TermsMapping
{
    public static LegalDocumentResponse ToResponse(LegalDocument d) =>
        new(d.Id, d.Kind, d.Version, d.Title, d.Body, d.ChangeSummary, d.PublishedAtUtc, d.IsPlaceholder);
}
