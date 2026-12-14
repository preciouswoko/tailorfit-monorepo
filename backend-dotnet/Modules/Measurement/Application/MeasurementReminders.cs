using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Measurement.Application;

public interface IMeasurementReminderRepository
{
    /// <summary>The settings row, tracked for changes (created with the defaults if it is missing).</summary>
    Task<MeasurementReminderSettings> GetSettingsAsync(CancellationToken ct = default);

    /// <summary>The user's reminder row, tracked for changes, or null when they have none yet.</summary>
    Task<MeasurementReminder?> FindAsync(string userId, CancellationToken ct = default);

    void Add(MeasurementReminder reminder);

    /// <summary>When the user last added a measurement version to any of their sets, or null when they have none.</summary>
    Task<DateTimeOffset?> LastMeasuredAtAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Up to <paramref name="limit"/> users, oldest overdue profile first, who have at least one profile older than its
    /// retake cutoff (<paramref name="childCutoff"/> for Child profiles, <paramref name="adultCutoff"/> for others) and
    /// have not turned reminders off.
    /// </summary>
    Task<IReadOnlyList<DueReminder>> ListDueAsync(
        DateTimeOffset adultCutoff, DateTimeOffset childCutoff, int limit, CancellationToken ct = default);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public sealed record DueReminder(string UserId, DateTimeOffset LastMeasuredAtUtc, string? OverdueSetName = null);

internal static class ReminderMapping
{
    public const string CustomerRole = "Customer";
    public const string ChangedConcurrently = "Someone else changed the reminder settings. Reload and try again.";

    public static MeasurementReminderResponse ToResponse(
        MeasurementReminderSettings settings, MeasurementReminder? reminder, DateTimeOffset? lastMeasured, DateTimeOffset now)
    {
        var due = lastMeasured is { } measured ? settings.DueAt(measured) : (DateTimeOffset?)null;
        return new MeasurementReminderResponse(
            reminder?.IsEnabled ?? true,
            settings.IsEnabled,
            settings.IntervalDays,
            lastMeasured,
            due,
            due is not null && due <= now,
            reminder?.LastRemindedAtUtc);
    }

    public static MeasurementReminderSettingsResponse ToResponse(MeasurementReminderSettings s) =>
        new(s.IsEnabled, s.IntervalDays, s.ChangedByUserId, s.ChangedAtUtc);
}

/// <summary>The caller's retake reminder: when their measurements are due and whether they get reminded.</summary>
public sealed class GetMyMeasurementReminder(IMeasurementReminderRepository reminders, TimeProvider clock)
{
    public async Task<MeasurementReminderResponse> HandleAsync(string userId, CancellationToken ct = default)
    {
        var settings = await reminders.GetSettingsAsync(ct);
        var reminder = await reminders.FindAsync(userId, ct);
        var lastMeasured = await reminders.LastMeasuredAtAsync(userId, ct);
        return ReminderMapping.ToResponse(settings, reminder, lastMeasured, clock.GetUtcNow());
    }
}

/// <summary>Turns the caller's retake reminders on or off.</summary>
public sealed class SetMyMeasurementReminder(IMeasurementReminderRepository reminders, TimeProvider clock)
{
    public async Task<Result<MeasurementReminderResponse>> HandleAsync(
        string userId, SetMeasurementReminderRequest request, CancellationToken ct = default)
    {
        if (request.Enabled is not { } enabled) return Error.Validation("enabled is required.");

        var now = clock.GetUtcNow();
        var reminder = await reminders.FindAsync(userId, ct);
        if (reminder is null)
        {
            reminder = MeasurementReminder.For(userId, now);
            reminders.Add(reminder);
        }
        reminder.SetEnabled(enabled, now);
        if (!await reminders.TrySaveChangesAsync(ct)) return Error.Conflict("Your reminder changed at the same time. Try again.");

        var settings = await reminders.GetSettingsAsync(ct);
        var lastMeasured = await reminders.LastMeasuredAtAsync(userId, ct);
        return ReminderMapping.ToResponse(settings, reminder, lastMeasured, now);
    }
}

public sealed class GetMeasurementReminderSettings(IMeasurementReminderRepository reminders)
{
    public async Task<MeasurementReminderSettingsResponse> HandleAsync(CancellationToken ct = default) =>
        ReminderMapping.ToResponse(await reminders.GetSettingsAsync(ct));
}

/// <summary>Admins switch retake reminders on or off for everyone and set the interval. Audit-logged.</summary>
public sealed class SetMeasurementReminderSettings(IMeasurementReminderRepository reminders, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<MeasurementReminderSettingsResponse>> HandleAsync(
        string adminUserId, SetMeasurementReminderSettingsRequest request, CancellationToken ct = default)
    {
        if (request.Enabled is not { } enabled) return Error.Validation("enabled is required.");
        if (request.IntervalDays is not { } days || !MeasurementReminderSettings.IsValidInterval(days))
            return Error.Validation(
                $"intervalDays must be a whole number from {MeasurementReminderSettings.MinIntervalDays} to {MeasurementReminderSettings.MaxIntervalDays}.");
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error.Validation("Give a reason.");
        if (reason.Length > MeasurementReminderSettings.MaxReasonLength)
            return Error.Validation($"reason is too long (max {MeasurementReminderSettings.MaxReasonLength} characters).");

        var settings = await reminders.GetSettingsAsync(ct);
        var before = $"{(settings.IsEnabled ? "on" : "off")}, every {settings.IntervalDays} days";
        settings.Change(enabled, days, adminUserId, clock.GetUtcNow());
        if (!await reminders.TrySaveChangesAsync(ct)) return Error.Conflict(ReminderMapping.ChangedConcurrently);

        await audit.RecordAsync(adminUserId, AuditActions.MeasurementReminderSettingsChanged, AuditSubjectTypes.MeasurementReminder,
            MeasurementReminderSettings.SingletonId,
            $"Retake reminders {before} to {(enabled ? "on" : "off")}, every {days} days. {reason}", ct);
        return ReminderMapping.ToResponse(settings);
    }
}

/// <summary>
/// Reminds customers whose newest measurements are older than the admin's interval to measure again, at most once per
/// interval, by push and in-app (never email). The message carries no measurements. Customers who withdrew body-scan
/// consent are only pointed to manual entry, never to a scan. Users who turned reminders off are skipped.
/// </summary>
public sealed class MeasurementReminderSweep(
    IMeasurementReminderRepository reminders,
    IUserDirectory users,
    IConsentRegistry consents,
    INotificationPublisher notifications,
    ILogger<MeasurementReminderSweep> logger)
{
    public const string Title = "Time to update your measurements";
    private const int BatchSize = 200;

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var settings = await reminders.GetSettingsAsync(ct);
        if (!settings.IsEnabled) return;

        var due = await reminders.ListDueAsync(now - settings.Interval, now - settings.ChildInterval, BatchSize, ct);
        var sent = 0;
        foreach (var item in due)
        {
            var reminder = await reminders.FindAsync(item.UserId, ct);
            if (reminder is null)
            {
                reminder = MeasurementReminder.For(item.UserId, now);
                reminders.Add(reminder);
            }
            // Marked before sending, so a failure after this point skips one reminder rather than repeating it.
            reminder.MarkReminded(now);
            if (!await reminders.TrySaveChangesAsync(ct)) continue;

            if (await users.GetRoleAsync(item.UserId, ct) != ReminderMapping.CustomerRole) continue;

            var canScan = await consents.HasCurrentConsentAsync(item.UserId, ConsentPurposes.BodyScanProcessing, ct);
            await notifications.NotifyUserAsync(item.UserId, ReminderMapping.CustomerRole, Title,
                Body(now - item.LastMeasuredAtUtc, canScan, item.OverdueSetName), sendEmail: false, ct);
            sent++;
        }

        if (sent > 0) logger.LogInformation("Measurement reminder sweep: {Sent} retake reminders sent.", sent);
    }

    public static string Body(TimeSpan age, bool canScan, string? profileName = null)
    {
        var months = Math.Max(1, (int)Math.Round(age.TotalDays / 30));
        var how = canScan ? "Take a new Quick Scan or update them by hand" : "Update them by hand in the Measure tab";
        var subject = string.IsNullOrWhiteSpace(profileName)
            ? "your measurements"
            : $"measurements for {profileName.Trim()}";
        return $"It's been about {months} month{(months == 1 ? "" : "s")} since you last updated {subject}. " +
               $"Bodies change, so a fresh set helps your tailor get the fit right. {how}. " +
               "You can turn these reminders off in the Measure tab.";
    }
}
