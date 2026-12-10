namespace TailorFit.Modules.Measurement.Contracts;

/// <summary>
/// The caller's retake reminder. <see cref="Enabled"/> is the customer's own choice; <see cref="ServiceEnabled"/> is
/// false when an admin has paused reminders for everyone. <see cref="IsDue"/> is true once the measurements are older
/// than the interval, whether or not reminders are on, so checkout can suggest a retake before a new order.
/// </summary>
public record MeasurementReminderResponse(
    bool Enabled,
    bool ServiceEnabled,
    int IntervalDays,
    DateTimeOffset? LastMeasuredAtUtc,
    DateTimeOffset? DueAtUtc,
    bool IsDue,
    DateTimeOffset? LastRemindedAtUtc);

public record SetMeasurementReminderRequest(bool? Enabled);

/// <summary>The admin's retake reminder settings.</summary>
public record MeasurementReminderSettingsResponse(
    bool Enabled,
    int IntervalDays,
    string? ChangedByUserId,
    DateTimeOffset? ChangedAtUtc);

/// <summary>Changes the retake reminder settings. <see cref="IntervalDays"/> is 30 to 730; a reason is required.</summary>
public record SetMeasurementReminderSettingsRequest(bool? Enabled, int? IntervalDays, string? Reason);
