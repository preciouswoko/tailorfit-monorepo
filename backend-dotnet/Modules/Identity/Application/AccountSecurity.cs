using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Identity.Application;

public interface IKnownDeviceRepository
{
    Task<IReadOnlyList<KnownDevice>> ListForUserAsync(string userId, CancellationToken ct = default);
    Task<KnownDevice?> FindAsync(string userId, string deviceId, CancellationToken ct = default);
    void Add(KnownDevice device);
}

public interface ISecurityEventRepository
{
    void Add(SecurityEvent securityEvent);
    Task<int> CountSinceAsync(string userId, string type, DateTimeOffset since, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListCountriesAsync(string userId, CancellationToken ct = default);
    Task<PagedResponse<SecurityEvent>> ListAsync(string? userId, string? type, PageRequest page, CancellationToken ct = default);
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface ILoginChallengeRepository
{
    Task<LoginChallenge?> FindAsync(string challengeId, CancellationToken ct = default);
    void Add(LoginChallenge challenge);
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken ct = default);
}

public interface IDormancyQueries
{
    /// <summary>Customers, Tailors and Riders not active since <paramref name="inactiveSince"/> and not yet alerted.</summary>
    Task<IReadOnlyList<User>> ListNewlyDormantAsync(DateTimeOffset inactiveSince, int limit, CancellationToken ct = default);
}

/// <summary>Country (ISO 3166 alpha-2) for the current request's IP address, or null when no provider is set up.</summary>
public interface IIpGeolocator
{
    string? CurrentCountry();
}

/// <summary>
/// Settings for account security. <see cref="DormantAfter"/> comes from DORMANT_AFTER_DAYS (default 90).
/// <see cref="AllowSignInWhenCodeEmailFails"/> comes from SIGN_IN_ALLOW_WHEN_CODE_EMAIL_FAILS (default false): only for a
/// staging host that can't send email, because it lets a new device in on the password alone.
/// </summary>
public sealed record AccountSecurityOptions(TimeSpan DormantAfter, bool AllowSignInWhenCodeEmailFails = false)
{
    public static readonly TimeSpan FailedSignInWindow = TimeSpan.FromMinutes(15);
    public const int FailedSignInAlertThreshold = 5;
}

/// <summary>What is known about a sign-in before it is allowed.</summary>
public sealed record SignInAssessment(string DeviceKey, string? Country, bool FirstDevice, bool NewDevice, bool NewCountry)
{
    /// <summary>A new device or country on an account that already has a device. The first device is never risky.</summary>
    public bool IsRisky => !FirstDevice && (NewDevice || NewCountry);
}

/// <summary>
/// Geo-tags account activity, keeps the device list and raises alerts (in-app, push and email) for new devices,
/// new countries and repeated failed sign-ins. Adds rows to the shared unit of work; the caller saves.
/// </summary>
public sealed class AccountActivity(
    IKnownDeviceRepository devices,
    ISecurityEventRepository events,
    IIpGeolocator geolocator,
    INotificationPublisher notifications,
    TimeProvider clock)
{
    public async Task<SignInAssessment> AssessAsync(User user, ClientOrigin origin, CancellationToken ct = default)
    {
        var key = DeviceKeys.For(origin);
        var country = geolocator.CurrentCountry();
        var known = await devices.ListForUserAsync(user.Id, ct);
        var countries = await events.ListCountriesAsync(user.Id, ct);

        return new SignInAssessment(
            key,
            country,
            FirstDevice: known.Count == 0,
            NewDevice: !known.Any(d => d.IsActive && d.DeviceKey == key),
            NewCountry: country is not null && countries.Count > 0 && !countries.Contains(country, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The first device and the sign-up event, saved together with the new user.</summary>
    public void TrackSignUp(User user, ClientOrigin origin)
    {
        var now = clock.GetUtcNow();
        var country = geolocator.CurrentCountry();
        devices.Add(KnownDevice.Register(user.Id, DeviceKeys.For(origin), origin, country, now));
        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.SignUp, origin, country, now));
        user.MarkActive(now);
    }

    /// <summary>Records an allowed sign-in, remembers the device and alerts the owner about anything new.</summary>
    public async Task TrackSignInAsync(User user, ClientOrigin origin, SignInAssessment assessment, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var device = (await devices.ListForUserAsync(user.Id, ct)).FirstOrDefault(d => d.DeviceKey == assessment.DeviceKey);
        if (device is null)
            devices.Add(KnownDevice.Register(user.Id, assessment.DeviceKey, origin, assessment.Country, now));
        else
            device.Seen(origin, assessment.Country, now);

        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.SignIn, origin, assessment.Country, now));
        user.MarkActive(now);

        if (assessment.FirstDevice) return;

        var label = DeviceKeys.LabelFor(origin.UserAgent);
        if (assessment.NewDevice)
        {
            events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.NewDevice, origin, assessment.Country, now));
            await notifications.NotifyUserAsync(user.Id, user.Role,
                "New device signed in",
                $"Your TailorFit account was signed in on a new device ({label}){Where(assessment.Country)} at {now:yyyy-MM-dd HH:mm} UTC. " +
                "If this wasn't you, open the app and choose 'This wasn't me' to sign out everywhere, then reset your password.",
                sendEmail: true, ct);
        }

        if (assessment.NewCountry)
        {
            events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.NewCountry, origin, assessment.Country, now));
            await notifications.NotifyUserAsync(user.Id, user.Role,
                "Unusual sign-in location",
                $"Your TailorFit account was signed in{Where(assessment.Country)}, a country we haven't seen you sign in from before. " +
                "If this wasn't you, choose 'This wasn't me' in the app and reset your password.",
                sendEmail: true, ct);
        }
    }

    /// <summary>Records a wrong password for a real account and alerts the owner once per window of repeated failures.</summary>
    public async Task TrackFailedSignInAsync(User user, ClientOrigin origin, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var country = geolocator.CurrentCountry();
        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.SignInFailed, origin, country, now));

        var since = now - AccountSecurityOptions.FailedSignInWindow;
        var failures = await events.CountSinceAsync(user.Id, SecurityEventTypes.SignInFailed, since, ct) + 1;
        if (failures >= AccountSecurityOptions.FailedSignInAlertThreshold
            && await events.CountSinceAsync(user.Id, SecurityEventTypes.RepeatedFailedSignIns, since, ct) == 0)
        {
            events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.RepeatedFailedSignIns, origin, country, now,
                $"{failures} failed sign-ins in 15 minutes"));
            await notifications.NotifyUserAsync(user.Id, user.Role,
                "Someone is trying to sign in to your account",
                $"There were {failures} failed sign-in attempts on your TailorFit account in the last 15 minutes{Where(country)}. " +
                "If this wasn't you, reset your password now.",
                sendEmail: true, ct);
        }

        await events.SaveChangesAsync(ct);
    }

    public void TrackChallenge(User user, ClientOrigin origin, SignInAssessment assessment) =>
        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.SignInChallenged, origin, assessment.Country, clock.GetUtcNow(),
            assessment.NewDevice ? "new device" : "new country"));

    private static string Where(string? country) => country is null ? string.Empty : $" from {country}";
}

/// <summary>Sends the 6-digit sign-in code. The code is never stored or logged.</summary>
public sealed class LoginChallenges(ILoginChallengeRepository challenges, ITransactionalEmail email, TimeProvider clock)
{
    public bool CanSend => email.IsConfigured;

    public async Task<LoginChallengeResponse?> TryIssueAsync(User user, string deviceKey, CancellationToken ct = default)
    {
        var (challenge, code) = LoginChallenge.Issue(user.Id, deviceKey, clock.GetUtcNow());
        var sent = await email.TrySendAsync(
            user.Email,
            $"Your TailorFit sign-in code: {code}",
            $"Hello {user.FullName},\n\nYour sign-in code is {code}. It works once, for 10 minutes.\n\n" +
            "We asked for it because the sign-in came from a new device or place. If you didn't try to sign in, " +
            "don't share this code, and reset your password.",
            ct);
        if (!sent) return null;
        challenges.Add(challenge);
        return new LoginChallengeResponse(challenge.Id, MaskEmail(user.Email), challenge.ExpiresAtUtc);
    }

    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? $"*{email[Math.Max(at, 0)..]}" : $"{email[0]}***{email[at..]}";
    }
}

/// <summary>Finishes a challenged sign-in with the emailed code. The device is then known.</summary>
public sealed class VerifyLogin(
    ILoginChallengeRepository challenges,
    IUserRepository users,
    IRefreshTokenRepository unitOfWork,
    AccountActivity activity,
    SessionIssuer sessions,
    TailorFit.Modules.Compliance.Contracts.IBlacklist blacklist,
    TimeProvider clock)
{
    public async Task<Result<AuthResponse>> HandleAsync(VerifyLoginRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        const string invalid = "That code is wrong or has expired. Sign in again to get a new code.";
        if (string.IsNullOrWhiteSpace(request.ChallengeId)) return Error.Unauthorized(invalid);

        var challenge = await challenges.FindAsync(request.ChallengeId, ct);
        if (challenge is null) return Error.Unauthorized(invalid);

        var completed = challenge.TryComplete(request.Code, clock.GetUtcNow());

        // Saves the completion (or the failed-attempt count) first: of two requests racing with the same code,
        // only one can complete it (row version).
        if (!await unitOfWork.TrySaveChangesAsync(ct) || !completed)
            return Error.Unauthorized(invalid);

        var user = await users.FindByIdAsync(challenge.UserId, ct);
        if (user is null) return Error.Unauthorized(invalid);

        if (await blacklist.IsBlacklistedAsync(new TailorFit.Modules.Compliance.Contracts.BlacklistCheck(user.Email, user.PhoneNumber, origin.DeviceId), ct))
            return Error.Forbidden(Messages.Blacklisted);

        // The code proves the owner approved the device the challenge was issued for.
        var assessment = await activity.AssessAsync(user, origin, ct) with { DeviceKey = challenge.DeviceKey };
        await activity.TrackSignInAsync(user, origin, assessment, ct);
        return await sessions.StartAsync(user, challenge.DeviceKey, ct);
    }
}

/// <summary>The caller's devices. IsCurrent marks the one making this request, so the app never offers to remove it.</summary>
public sealed class ListMyDevices(IKnownDeviceRepository devices)
{
    public async Task<IReadOnlyList<KnownDeviceResponse>> HandleAsync(string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var currentKey = DeviceKeys.For(origin);
        return (await devices.ListForUserAsync(userId, ct)).Where(d => d.IsActive)
            .OrderByDescending(d => d.LastSeenAtUtc)
            .Select(d => SecurityMapping.ToResponse(d) with { IsCurrent = d.DeviceKey == currentKey })
            .ToList();
    }
}

/// <summary>Forgets a device and ends its sessions; its next sign-in needs an emailed code.</summary>
public sealed class RemoveMyDevice(
    IKnownDeviceRepository devices,
    IRefreshTokenRepository refreshTokens,
    ISecurityEventRepository events,
    TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string deviceId, ClientOrigin origin, CancellationToken ct = default)
    {
        var device = await devices.FindAsync(userId, deviceId, ct);
        if (device is null || !device.IsActive) return Error.NotFound();

        var now = clock.GetUtcNow();
        await refreshTokens.RevokeForUserDeviceAsync(userId, device.DeviceKey, now, ct);
        device.Remove(now);
        events.Add(SecurityEvent.Record(userId, SecurityEventTypes.DeviceRemoved, origin, null, now, device.Label));
        await refreshTokens.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary>"This wasn't me": ends every session of the account on every device.</summary>
public sealed class SignOutEverywhere(IRefreshTokenRepository refreshTokens, ISecurityEventRepository events, TimeProvider clock)
{
    public async Task HandleAsync(string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        await refreshTokens.RevokeAllForUserAsync(userId, now, ct);
        events.Add(SecurityEvent.Record(userId, SecurityEventTypes.SignedOutEverywhere, origin, null, now));
        await refreshTokens.SaveChangesAsync(ct);
    }
}

public sealed class ListSecurityEvents(ISecurityEventRepository events)
{
    public async Task<Result<PagedResponse<SecurityEventResponse>>> HandleAsync(
        string? userId, string? type, PageRequest page, CancellationToken ct = default)
    {
        string? matched = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            matched = SecurityEventTypes.Match(type);
            if (matched is null) return Error.Validation($"Type must be one of {string.Join(", ", SecurityEventTypes.All)}.");
        }

        var result = await events.ListAsync(userId, matched, page, ct);
        return new PagedResponse<SecurityEventResponse>(
            result.Items.Select(SecurityMapping.ToResponse).ToList(), result.Page, result.PageSize, result.Total);
    }
}

public sealed class GetUserSecurityOverview(IUserRepository users, IKnownDeviceRepository devices, ISecurityEventRepository events)
{
    public async Task<Result<UserSecurityOverviewResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        var known = await devices.ListForUserAsync(userId, ct);
        var recent = await events.ListAsync(userId, null, new PageRequest(1, PageRequest.MaxPageSize), ct);
        return new UserSecurityOverviewResponse(
            user.Id,
            user.LastActiveAtUtc,
            user.IsDormant,
            known.OrderByDescending(d => d.LastSeenAtUtc).Select(SecurityMapping.ToResponse).ToList(),
            recent.Items.Select(SecurityMapping.ToResponse).ToList());
    }
}

/// <summary>
/// Daily housekeeping: alerts accounts that have been inactive for <see cref="AccountSecurityOptions.DormantAfter"/>
/// (payouts stay frozen until they sign in again), and deletes security events past their retention, old challenges and
/// wrong-password counts that no longer matter.
/// </summary>
public sealed class AccountSecuritySweep(
    IDormancyQueries dormancy,
    ISecurityEventRepository events,
    ILoginChallengeRepository challenges,
    IPasswordThrottleRepository throttles,
    IUserRepository users,
    INotificationPublisher notifications,
    AccountSecurityOptions options,
    ILogger<AccountSecuritySweep> logger)
{
    private const int BatchSize = 200;

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var dormant = await dormancy.ListNewlyDormantAsync(now - options.DormantAfter, BatchSize, ct);
        foreach (var user in dormant)
        {
            user.MarkDormant(now);
            events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.DormantAlert, ClientOrigin.Unknown, null, now));
            await notifications.NotifyUserAsync(user.Id, user.Role,
                "Your TailorFit account is dormant",
                $"You haven't used TailorFit for {options.DormantAfter.TotalDays:0} days, so we've marked your account dormant " +
                "and paused any payouts. Sign in to reactivate it. If you didn't expect this message, reset your password.",
                sendEmail: true, ct);
        }
        await users.SaveChangesAsync(ct);

        var purged = await events.DeleteOlderThanAsync(now - SecurityEvent.Retention, ct);
        var expired = await challenges.DeleteExpiredAsync(now - TimeSpan.FromDays(1), ct);
        await throttles.DeleteOlderThanAsync(now - PasswordThrottle.ForgetAfter, ct);
        if (dormant.Count > 0 || purged > 0 || expired > 0)
            logger.LogInformation(
                "Account security sweep: {Dormant} dormant alerts, {Purged} old events and {Expired} old challenges removed.",
                dormant.Count, purged, expired);
    }
}

/// <summary><see cref="ISecurityEvents"/> for other modules.</summary>
public sealed class SecurityEvents(ISecurityEventRepository events, IIpGeolocator geolocator, TimeProvider clock) : ISecurityEvents
{
    public async Task RecordAsync(string userId, string type, ClientOrigin origin, string? detail = null, CancellationToken ct = default)
    {
        var matched = SecurityEventTypes.Match(type) ?? throw new ArgumentException($"Unknown security event type {type}.", nameof(type));
        events.Add(SecurityEvent.Record(userId, matched, origin, geolocator.CurrentCountry(), clock.GetUtcNow(), detail));
        await events.SaveChangesAsync(ct);
    }
}

/// <summary><see cref="IAccountStatus"/> for other modules.</summary>
public sealed class AccountStatus(IUserRepository users) : IAccountStatus
{
    public async Task<bool> IsDormantAsync(string userId, CancellationToken ct = default) =>
        (await users.FindByIdAsync(userId, ct))?.IsDormant ?? false;
}

internal static class SecurityMapping
{
    public static KnownDeviceResponse ToResponse(KnownDevice d) =>
        new(d.Id, d.Label, d.FirstSeenAtUtc, d.LastSeenAtUtc, d.LastIpAddress, d.LastCountry);

    public static SecurityEventResponse ToResponse(SecurityEvent e) =>
        new(e.Id, e.UserId, e.Type, e.CreatedAtUtc, e.IpAddress, e.Country, e.Latitude, e.Longitude, e.DeviceLabel, e.Detail);
}
