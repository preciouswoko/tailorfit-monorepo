using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Infrastructure.Persistence;

internal sealed class MeasurementReminderSettingsConfiguration : IEntityTypeConfiguration<MeasurementReminderSettings>
{
    public void Configure(EntityTypeBuilder<MeasurementReminderSettings> builder)
    {
        builder.ToTable("MeasurementReminderSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(32);
        builder.Property(s => s.ChangedByUserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(s => s.Interval);
        builder.Ignore(s => s.ChildInterval);
        builder.HasData(new
        {
            Id = MeasurementReminderSettings.SingletonId,
            IsEnabled = true,
            IntervalDays = MeasurementReminderSettings.DefaultIntervalDays
        });
    }
}

internal sealed class MeasurementReminderConfiguration : IEntityTypeConfiguration<MeasurementReminder>
{
    public void Configure(EntityTypeBuilder<MeasurementReminder> builder)
    {
        builder.ToTable("MeasurementReminders");
        builder.HasKey(r => r.UserId);
        builder.Property(r => r.UserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class MeasurementReminderRepository(TailorFitDbContext db) : IMeasurementReminderRepository
{
    private DbSet<MeasurementReminder> Reminders => db.Set<MeasurementReminder>();

    public async Task<MeasurementReminderSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var settings = await db.Set<MeasurementReminderSettings>()
            .FirstOrDefaultAsync(s => s.Id == MeasurementReminderSettings.SingletonId, ct);
        if (settings is not null) return settings;
        settings = MeasurementReminderSettings.Default();
        db.Set<MeasurementReminderSettings>().Add(settings);
        return settings;
    }

    public Task<MeasurementReminder?> FindAsync(string userId, CancellationToken ct = default) =>
        Reminders.FirstOrDefaultAsync(r => r.UserId == userId, ct);

    public void Add(MeasurementReminder reminder) => Reminders.Add(reminder);

    public Task<DateTimeOffset?> LastMeasuredAtAsync(string userId, CancellationToken ct = default) =>
        db.Set<MeasurementSet>()
            .Where(s => s.OwnerUserId == userId)
            .MaxAsync(s => (DateTimeOffset?)s.UpdatedAtUtc, ct);

    public async Task<IReadOnlyList<DueReminder>> ListDueAsync(
        DateTimeOffset adultCutoff, DateTimeOffset childCutoff, int limit, CancellationToken ct = default)
    {
        // A user is reminded when any saved profile passes its retake interval (Child profiles use childCutoff, others use adultCutoff).
        var overdueSets = await (
            from s in db.Set<MeasurementSet>().AsNoTracking()
            where (s.Relationship == MeasurementRelationship.Child && s.UpdatedAtUtc <= childCutoff)
               || (s.Relationship != MeasurementRelationship.Child && s.UpdatedAtUtc <= adultCutoff)
            join r in Reminders on s.OwnerUserId equals r.UserId into matched
            from r in matched.DefaultIfEmpty()
            where r == null
               || (r.IsEnabled && (r.LastRemindedAtUtc == null
                   || (s.Relationship == MeasurementRelationship.Child && r.LastRemindedAtUtc <= childCutoff)
                   || (s.Relationship != MeasurementRelationship.Child && r.LastRemindedAtUtc <= adultCutoff)))
            orderby s.UpdatedAtUtc
            select new { s.OwnerUserId, s.UpdatedAtUtc, s.Name, s.Relationship })
            .Take(limit * 4)
            .ToListAsync(ct);

        return overdueSets
            .GroupBy(x => x.OwnerUserId)
            .Select(g =>
            {
                var oldest = g.First();
                var profileName = oldest.Relationship == MeasurementRelationship.Self
                    && string.Equals(oldest.Name, MeasurementSet.DefaultName, StringComparison.OrdinalIgnoreCase)
                    ? null
                    : oldest.Name;
                return new DueReminder(oldest.OwnerUserId, oldest.UpdatedAtUtc, profileName);
            })
            .Take(limit)
            .ToList();
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
