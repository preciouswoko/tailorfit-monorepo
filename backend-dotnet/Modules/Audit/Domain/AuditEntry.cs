namespace TailorFit.Modules.Audit.Domain;

/// <summary>
/// One privileged action, kept forever. Append-only: there is no mutator and no delete anywhere, and the API can
/// only read entries. Details are short text for humans, never tokens, document links or personal data beyond ids.
/// </summary>
public sealed class AuditEntry
{
    public const int MaxActorIdLength = 64;
    public const int MaxActionLength = 100;
    public const int MaxSubjectTypeLength = 32;
    public const int MaxSubjectIdLength = 64;
    public const int MaxDetailsLength = 2000;

    private AuditEntry() { }

    public string Id { get; private set; } = $"AUD-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
    public string ActorUserId { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string SubjectType { get; private set; } = string.Empty;
    public string SubjectId { get; private set; } = string.Empty;
    public string Details { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    /// <summary>Creates the entry; callers are server code, so a bad id or action is a bug and throws.</summary>
    public static AuditEntry Record(
        string actorUserId, string action, string subjectType, string subjectId, string? details, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(actorUserId) || actorUserId.Length > MaxActorIdLength)
            throw new ArgumentException($"An audit entry needs an actor id of at most {MaxActorIdLength} characters.", nameof(actorUserId));
        if (string.IsNullOrWhiteSpace(action) || action.Length > MaxActionLength)
            throw new ArgumentException($"An audit entry needs an action of at most {MaxActionLength} characters.", nameof(action));
        if (string.IsNullOrWhiteSpace(subjectType) || subjectType.Length > MaxSubjectTypeLength)
            throw new ArgumentException($"An audit entry needs a subject type of at most {MaxSubjectTypeLength} characters.", nameof(subjectType));
        if (string.IsNullOrWhiteSpace(subjectId) || subjectId.Length > MaxSubjectIdLength)
            throw new ArgumentException($"An audit entry needs a subject id of at most {MaxSubjectIdLength} characters.", nameof(subjectId));

        return new AuditEntry
        {
            ActorUserId = actorUserId.Trim(),
            Action = action.Trim(),
            SubjectType = subjectType.Trim(),
            SubjectId = subjectId.Trim(),
            Details = Clip(details),
            CreatedAtUtc = now
        };
    }

    /// <summary>Keeps the column within its limit instead of failing a change that already happened.</summary>
    private static string Clip(string? details)
    {
        var text = details?.Trim() ?? string.Empty;
        return text.Length <= MaxDetailsLength ? text : text[..MaxDetailsLength];
    }
}
