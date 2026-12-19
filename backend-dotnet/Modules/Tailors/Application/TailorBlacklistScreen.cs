using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>A tailor to screen: their account and the business phone on their profile, which may differ from the account's.</summary>
public sealed record TailorToScreen(string UserId, string? BusinessPhone);

/// <summary>
/// Finds which tailors are blacklisted, by their account email and phone and their business phone. Used wherever
/// customers are shown tailors to pick from: tailor matching (T30) and design suggestions (T38, T41).
/// </summary>
public sealed class TailorBlacklistScreen(IUserDirectory users, IBlacklist blacklist)
{
    /// <summary>The user ids of the blacklisted tailors among <paramref name="tailors"/>.</summary>
    public async Task<IReadOnlySet<string>> BlockedAsync(IReadOnlyCollection<TailorToScreen> tailors, CancellationToken ct = default)
    {
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        var byUser = tailors.GroupBy(t => t.UserId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        if (byUser.Count == 0) return blocked;

        var contacts = (await users.GetContactsAsync(byUser.Keys.ToList(), ct)).ToDictionary(c => c.UserId, StringComparer.Ordinal);
        foreach (var (userId, tailor) in byUser)
        {
            contacts.TryGetValue(userId, out var contact);
            var isBlocked = contact is not null
                && await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct);

            if (!isBlocked && !string.IsNullOrWhiteSpace(tailor.BusinessPhone)
                && !string.Equals(tailor.BusinessPhone, contact?.PhoneNumber, StringComparison.Ordinal))
            {
                isBlocked = await blacklist.IsBlacklistedAsync(new BlacklistCheck(PhoneNumber: tailor.BusinessPhone), ct);
            }

            if (isBlocked) blocked.Add(userId);
        }
        return blocked;
    }
}
