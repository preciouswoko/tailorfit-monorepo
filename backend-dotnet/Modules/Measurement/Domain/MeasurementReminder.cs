namespace TailorFit.Modules.Measurement.Domain;

/// <summary>
/// The admin's settings for retake reminders: whether they are sent at all, and how long after a customer last
/// updated their measurements (in any set, from any source) they are reminded to measure again. One row.
/// </summary>
public sealed class MeasurementReminderSettings
{
    public const string SingletonId = "reminders";
    public const int DefaultIntervalDays = 180;
    public const int ChildIntervalDays = 90;
    public const int MinIntervalDays = 30;
    public const int MaxIntervalDays = 730;
    public const int MaxReasonLength = 500;

    private MeasurementReminderSettings() { }

    public string Id { get; private set; } = SingletonId;
    public bool IsEnabled { get; private set; } = true;
    public int IntervalDays { get; private set; } = DefaultIntervalDays;
    public string? ChangedByUserId { get; private set; }
    public DateTimeOffset? ChangedAtUtc { get; private set; }

    public TimeSpan Interval => TimeSpan.FromDays(IntervalDays);

    /// <summary>Children grow faster than adults, so Child profiles use at most <see cref="ChildIntervalDays"/> days.</summary>
    public TimeSpan ChildInterval => TimeSpan.FromDays(Math.Min(IntervalDays, ChildIntervalDays));

    public TimeSpan IntervalFor(MeasurementRelationship relationship) =>
        relationship == MeasurementRelationship.Child ? ChildInterval : Interval;

    public static MeasurementReminderSettings Default() => new();

    public static bool IsValidInterval(int days) => days is >= MinIntervalDays and <= MaxIntervalDays;

    public void Change(bool enabled, int intervalDays, string adminUserId, DateTimeOffset now)
    {
        if (!IsValidInterval(intervalDays))
            throw new ArgumentOutOfRangeException(nameof(intervalDays), $"The interval must be {MinIntervalDays} to {MaxIntervalDays} days.");
        IsEnabled = enabled;
        IntervalDays = intervalDays;
        ChangedByUserId = adminUserId;
        ChangedAtUtc = now;
    }

    /// <summary>When measurements last updated at <paramref name="lastMeasuredAtUtc"/> are due for a retake.</summary>
    public DateTimeOffset DueAt(DateTimeOffset lastMeasuredAtUtc) => lastMeasuredAtUtc + Interval;
}

/// <summary>
/// One customer's retake reminders: whether they want them, and when the sweep last dealt with them. A missing row
/// means reminders are on and none has been sent yet.
/// </summary>
public sealed class MeasurementReminder
{
    private MeasurementReminder() { }

    public string UserId { get; private set; } = string.Empty;
    public bool IsEnabled { get; private set; } = true;

    /// <summary>
    /// When the sweep last reminded this user, or decided not to (for example because they are not a customer). The
    /// next reminder waits a full interval from here, so nobody is reminded more than once per interval.
    /// </summary>
    public DateTimeOffset? LastRemindedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static MeasurementReminder For(string userId, DateTimeOffset now) => new() { UserId = userId, UpdatedAtUtc = now };

    public void SetEnabled(bool enabled, DateTimeOffset now)
    {
        IsEnabled = enabled;
        UpdatedAtUtc = now;
    }

    public void MarkReminded(DateTimeOffset now)
    {
        LastRemindedAtUtc = now;
        UpdatedAtUtc = now;
    }
}
